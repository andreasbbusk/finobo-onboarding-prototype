# ADR: Run the backend on .NET 10 and Azure

## Status

Accepted — 2026-08-20, René. The data-layer decisions E1–E11 below were taken between
2026-08-20 and 2026-09-08. E7 is still open.

## Context

The backend was a TypeScript Fastify app on Vercel, over Supabase's Postgres and its auth
service (GoTrue). Four things moved it:

- **Hosting.** Fastify is a long-lived process, and Vercel ran it serverless. Whatever it
  held in memory (rate limits, OTP quotas, token caches) lived per instance and died with it,
  so the OTP quotas were in effect not enforced, and deploys that built green failed only at
  runtime. A long-running container fixes the lifecycle, in any language.
- **Identity (E9).** Customers and staff are to share one identity model under Entra, and
  staff are already in Entra ID. That is a business decision with a deadline inside twelve
  months. Once GoTrue goes, `auth.users` goes, and so does the reason to keep Postgres at
  Supabase.
- **Data residency (E10).** Data must stay in the EU. Danish residency is not required. The
  Supabase project ran in `eu-central-2`, which is Zürich.
- **Language.** C# is the backend owner's working language, Microsoft's identity libraries
  are first-class in .NET, and a two-month-old codebase was as cheap to port as it would
  ever be.

## Decision

Rewrite the backend in .NET 10 (ASP.NET Core) and move the platform to Azure: the API on
Azure Container Apps, Postgres on Azure Database for PostgreSQL Flexible Server, customer
sign-in on Microsoft Entra External ID, and every resource in Bicep. Row level security
stays the authorization model inside the database.

The outcomes that hold today:

| # | Decision | Where it shows |
| --- | --- | --- |
| E1 | Postgres runs on Azure Database for PostgreSQL Flexible Server, major 17 | `bicep/modules/postgres.bicep` |
| E2 | EF Core on Npgsql, straight to Postgres. No PostgREST client, no `supabase-csharp` | `apps/api/Directory.Packages.props` |
| E3 | Every query runs inside a `PlatformScope`, a tripwire armed in Development throws on one that does not, and isolation tests prove the policies | `Persistence/Scopes/`, `IntegrationTests/Persistence/` |
| E4 | The API's login is NOINHERIT and holds nothing until a scope enters a role, so a query outside a scope fails with `42501` | `Sql/Bootstrap/0001_platform_roles.sql`, `RuntimePrincipal.cs` |
| E5 | Every `platform` table forces RLS. The backend roles reach past a caller's rows through one policy per table, and no role has `BYPASSRLS` | `Sql/Hardening/forced_row_security.sql` |
| E6 | Access tokens are validated locally against the tenant's signing keys, with no call to the identity provider per request | `PlatformAuthenticationStartup.cs` |
| E7 | **Open.** Staff access to customer data: an RLS staff claim, or the backend role plus authorization in C# | — |
| E8 | No event trigger. Every runner run enables and forces RLS on each table, and the role-model invariant fails the run on drift | `Sql/Invariant/role_model.sql`, `SchemaInvariantTests` |
| E9 | One identity model under Entra: customers on Entra External ID. The staff scheme registers only where `Entra:Staff` is configured, and nothing configures it yet (D133) | `PlatformAuthenticationStartup.cs` |
| E10 | EU residency: the resource groups are created in `westeurope`, and every template takes its region from them | `bicep/platform.bicep` |
| E11 | Npgsql, configured in one method, so a commercial provider (Devart) stays a small swap | `PlatformConnection.UseNpgsqlSessionMode` |

### RLS survives EF Core

The comparison study this ADR replaces said, in its docs 04 and 05, that EF Core rules
out RLS. It does not: EF Core bypasses PostgREST, not RLS. `PlatformScopeFactory` does inside
one transaction what PostgREST did per request, `set local role authenticated` and then
`set_config('request.jwt.claims', …, true)`, so a policy's `auth.uid()` still names the
caller. The policies are still SQL, and `forced_row_security.sql` forces them on the table
owner too. [The RLS scope](../api/reference/rls-scope.md) has the mechanism.

## Alternatives considered

- **Stay on TypeScript and move to Azure Container Apps.** Fixes the hosting problem for a
  fraction of the cost, and nothing else. The identity and data moves (E9, E10) had to happen
  anyway, and they are most of the work in either language.
- **Keep Postgres at Supabase and reach it with Npgsql.** The data-layer study's own
  recommendation, since RLS and `auth.uid()` work there unchanged. E9 removed GoTrue, and with
  it the reason to stay. E10 ruled out Zürich.
- **Keep Supabase Auth over Azure Postgres.** The hosted auth service cannot use an external
  database, self-hosting GoTrue is more operations than a two-person team wants, and Supabase
  did not accept Entra as a third-party token issuer.

## Consequences

- One backend and one set of authorization rules: SQL policies in the database, guards on
  the endpoints.
- Data in the EU, and no database passwords. Postgres accepts Entra authentication only, and
  the API and the migrator log in with managed identities.
- A locally validated access token stays valid until it expires. Signing out everywhere,
  changing a password and finishing a reset therefore also raise a per-person revocation
  floor, which every customer authorization policy in the API checks (D153).
- Npgsql is community-maintained by a handful of people. E11 accepts that and keeps the seam
  small.

## Revisit when

- A staff-facing consumer is planned. E7 has to be decided before it, because the answer
  decides whether staff reads go through RLS at all.
- Npgsql's maintenance becomes a risk. That is E11's trigger to move to Devart.
