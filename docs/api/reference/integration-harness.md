# The integration harness

The harness raises a throwaway Postgres, applies the schema by calling the schema runner, and
runs the integration suite against it through the production seams. What a normal run does,
the files, and why the container mode is shaped as it is are in the
[harness README](../../../apps/api/tests/FinoboPlatform.IntegrationTests/Harness/README.md).
This page covers the two things that need more room: the external-server mode, and which lock
refuses a caller on the tables with no policy of their own. The runner itself is
[the schema runner](schema-migrations.md); the seam the tests enter through is
[the RLS scope](rls-scope.md).

## The one switch: an external server

By default the harness raises its own container. **Setting `FINOBO_HARNESS_SERVER` points the
whole suite at a server it does not own**: the Azure Flexible Server, reached from inside its
network. [`Dockerfile.isolation`](../../../apps/api/Dockerfile.isolation) builds the image for
that; the Container Apps Job and the workflow that would run it do not exist yet. The
environment is read in one place, `HarnessTarget`, once per run: `HarnessServer.Create` takes
its settings from there and the skips below ask its `IsExternal`, so the fixture and the skip
conditions cannot disagree.

| Variable | Holds |
| -------- | ----- |
| `FINOBO_HARNESS_SERVER` | the host, optionally `host:port`; set means external mode |
| `FINOBO_HARNESS_ADMIN_PRINCIPAL` / `_ADMIN_CLIENT_ID` | the migrator identity: the server's Entra administrator, which the schema runner and every DDL statement run as |
| `FINOBO_HARNESS_APP_PRINCIPAL` / `_APP_CLIENT_ID` | the API identity, the login the product connects as |
| `FINOBO_HARNESS_REHEARSAL_PASSWORD` | rehearsal only: a password in place of both tokens, against a local Postgres |

The principal is the role name the server matches a login against, and the client id is what
the token is requested for; they are never the same string. A server named without its logins
fails at fixture start, naming the missing one. The rehearsal password also drops TLS from
`VerifyFull` to `Prefer`, so it is accepted only when `FINOBO_HARNESS_SERVER` is a loopback
host, and refused for any other; `ExternalServerGuardTests` pins that. The fixture prints the
mode it runs in when it starts.

**Why it has to be this shape.** `bicep/modules/postgres.bicep` sets `passwordAuth: 'Disabled'`,
so the three password logins the container mode uses cannot exist there. External mode has two
logins, both Entra identities presenting tokens through the production `EntraDatabaseToken`,
and the fixture's own providers go through `AddPlatformPersistence`'s token path. The owner
connection is the administrator with `Options=-c role=finobo_owner`: the administrator is a
member of `finobo_owner` with `SET`, the startup option makes `current_user` the owner, which is
what `PlatformStartupChecks` and the owner assertions read, and `DISCARD ALL` resets to it
rather than past it.

## What happens to the shared cluster

**The harness itself** runs no prelude, sets no password and grants no `login`, because roles
are cluster-wide and would outlive the run. It creates one database, named
`harness_<utc timestamp>_<random>`, applies the schema to it, and drops it on dispose.
`HarnessDatabaseName.EnsureOwned` refuses any other name, `platform` in any case and anything
without the prefix, every time it names its database: each connection string, the `create` and
the `drop`, before any statement is sent.

**The schema runner rewrites cluster-wide rows anyway.** Its role bootstrap,
`Sql/Bootstrap/0001_platform_roles.sql`, is database-scoped while the roles it touches are not.
For the fixture's database and for every probe database `SchemaRunnerTests` creates, it runs
`alter role finobo_app with login noinherit`, revokes and re-grants `authenticated` and
`service_role` to `finobo_app`, and grants `finobo_owner` and `finobo_definer` to the
administrator. Each run converges to the same content, but it rewrites the rows. Two details
make the convergence harder than it looks, and a fresh container cannot show either, so the
script asserts them itself:

- **Re-granting an existing membership does not update its options**, so the converge path
  revokes before it re-grants.
- **`revoke` is grantor-scoped.** It removes only memberships the current role granted, so one
  granted by anybody else survives with its inheriting option intact. The script therefore ends
  in a `do` block that names the inheriting memberships and raises rather than converging
  silently.

Every fresh harness or probe database creates `anon` in `0001` and drops it again at the end of
the run, unless another database on the same server still grants it, so a leaked `harness_*` or
`probe_*` database keeps `anon` alive for every other database on the cluster.

The harness does not suppress any of this, because a harness that skipped the bootstrap would
no longer apply the schema a deployment applies. The operating rules follow:

- **Build the job image from the commit the deployed migrator was built from.** A different
  bootstrap would converge the shared roles to a different role model, and the deployed API
  would run against it.
- **Never let the isolation job overlap a migrator job.** Both rewrite the same role rows.
- **Run one collection at a time, and one run at a time.** Everything the run creates is shared
  by every run on the server: the `probe_*` databases `ThrowawayDatabase` makes and the role
  rewrites above. The image passes `-parallelMode none`, and the job has to allow one execution.
- **A crashed run leaks databases under both prefixes**, `harness_*` and `probe_*`, because
  dispose never ran. Drop them by hand, as the administrator, after checking no run is live.
- **In external mode the administrator cannot terminate the runtime login's pooled
  connections** (`42501`). The fixture disposes its providers, whose token data sources
  `ClearAllPools()` does not reach, before it drops its database — reverse that order and the
  drop itself fails, leaking the database.

**Eleven tests skip in external mode**, each with its reason in the runner output, through xUnit
v3's `SkipWhen = nameof(HarnessTarget.IsExternal)`:

| Test | Why it cannot run there |
| ---- | ----------------------- |
| `TokenAuthenticatedLoginTests` (1) | creates a password login, and the server accepts none |
| `RuntimePrincipalTests` (5) | three install a stand-in `pgaadauth_create_principal`, which collides with the real one; two need a cluster without `azure_pg_admin` |
| `SchemaRunnerTests`, the two principal-grant tests | the real `pgaadauth_create_principal` rejects the probe name |
| `SchemaRunnerTests`, the bootstrap's `BYPASSRLS` strip | needs a login holding `BYPASSRLS`, and the server grants it to no one |
| `SchemaRunnerTests`, the clean-install `anon` check | another database on the shared server may still grant `anon`, which keeps the role |
| `ScaffoldDriftTests` (1) | needs the SDK, `dotnet-ef` and the source tree, which the image does not carry |

All eleven keep running in container mode, which is where they prove anything.

**Rehearsing it locally.** Against a plain `postgres:17.11`, create a
`LOGIN NOSUPERUSER CREATEDB CREATEROLE` administrator with a password and a `platform` database
it owns, and run the migrator there **as that administrator** with
`--grant-principal <runtime login>`, so the administrator creates the runtime login as on
Azure; created by the superuser instead, the suite's grants to it fail with `42501`. Give that
login the same password, then run the suite against `127.0.0.1:<port>` with the four variables
and `FINOBO_HARNESS_REHEARSAL_PASSWORD`. That exercises everything except token acquisition,
TLS and the token data source: in a rehearsal the fixture's providers log in by password,
because the token path forces `VerifyFull` and a loopback Postgres without a certificate
refuses it.

## The tables with no policy of their own, and which lock refuses

Every `platform` table carries the backend policy. `auth_flow`, `bank`, `calculator_audit`,
`consent_policy_version`, `finobo_consultant`, `meeting_booking`, `meeting_closed_day` and `service_token` carry nothing else, so no signed-in
caller is named in a policy on them. `SchemaInvariantTests` covers them, and the obvious reading credits row-level security
with a refusal that comes from somewhere else.

**The refusal an `authenticated` scope meets is the missing table grant, not RLS.** None of them
grants `authenticated` anything, so Postgres stops the statement at the privilege check,
before any policy is consulted, with `42501 permission denied for table …`.
`A_table_with_no_subject_policy_is_out_of_reach_from_a_user_scope` asserts that text rather
than the SQLSTATE alone, because RLS with no policy would answer a `select` with **no rows**,
not an error. The scope is proved to be a real `authenticated` one by counting the subject's
own `person` row inside the same scope, ahead of the refused read.

**Forced row-level security is the second lock, and it is asserted from the catalogue.**
`Every_platform_table_forces_row_level_security_and_is_owned_by_finobo_owner` reads `pg_class`
for every table. Making that lock bite would mean granting `select` to `authenticated` on a
table of one-time codes, the exact grant the first lock exists to withhold. So only one of the
two locks can be shown working, which is why `PolicylessTables` requires a written deny note
per table: another such table has to be argued for rather than counted.
