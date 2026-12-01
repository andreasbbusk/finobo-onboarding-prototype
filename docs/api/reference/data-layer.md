# The data layer

How the connection is built, what fails startup rather than the first request, and how the
scaffolded `DbContext` is regenerated. The short rules (never hand-edit the generated half,
never relax the reference rule) are in [`apps/api/src/AGENTS.md`](../../../apps/api/src/AGENTS.md) and
[`Persistence/AGENTS.md`](../../../apps/api/src/FinoboPlatform.Infrastructure/Persistence/AGENTS.md).

| Read | When |
| ---- | ---- |
| [The RLS scope](rls-scope.md) | writing a query or a repository: which role it runs as, and why a forgotten scope is loud |
| [The integration harness](integration-harness.md) | changing a role grant, or how a test reaches the database |
| [The schema runner](schema-migrations.md) | adding a SQL script, or changing the role model |
| [Database access](../../setup/database-access.md) | opening a session on dev or staging yourself |

## Connecting

The connection string comes from configuration; the pool settings do not. In Azure,
`bicep/api.bicep` sets it as `ConnectionStrings__Platform` for every environment (D182). A pull
request preview's names dev's `platform`, or its own `platform_pr<N>` when its schema differs from
staging's (D195). It holds no password, so it is
not a vault secret, and the API's vault provider skips a copy left in an environment's vault, which
would otherwise win as the last configuration source.
`Persistence/Connection/PlatformConnection.cs` is the only place `UseNpgsql` is called and the
only place the effective connection string is built, so DI, the design-time factory and the
test harness all get the same settings. Dev, staging and prod each have an Azure Database for
PostgreSQL flexible server.

```
Host=psql-dev-platform-finobo.postgres.database.azure.com;Database=platform;Username=id-dev-platform-api;SSL Mode=VerifyFull
```

| Setting | Value | Why |
| ------- | ----- | --- |
| `Maximum Pool Size` | **3** | what the tightest server budget leaves the API's one replica, with room to spare; the arithmetic is below |
| `Minimum Pool Size` | **0** | an idle replica must not hold slots out of that ceiling |
| `Multiplexing` | **false** (the default) | multiplexing breaks session state. **Rejected, not corrected**, if the configuration asks for it |
| `No Reset On Close` | **false** (the default) | session state must not survive the return to the pool. Also rejected rather than corrected |

The settings are applied through `NpgsqlConnectionStringBuilder` properties rather than by
appending text, because Npgsql rejects the SqlClient spellings `Max Pool Size=` and
`Min Pool Size=` with an `ArgumentException`, and a property name cannot be misspelled.

`No Reset On Close=true` is what a transaction-mode pooler requires, and the startup assertion
rejects it, so this connection is built for session mode only.

### Where the pool ceiling comes from

Both servers run `Standard_B1ms`, where `max_connections` is **50** and Azure reserves 15 for
replication and monitoring (`reserved_connections` 5 and `superuser_reserved_connections` 10 on both,
read from the servers;
[limits](https://learn.microsoft.com/en-us/azure/postgresql/configure-maintain/concepts-limits)
says the reservation can change, so re-read it before raising anything here).

The API runs one replica in every environment (René, 2026-10-15). A deploy or platform
maintenance still runs two for a moment: Container Apps keeps the old revision serving until the
new one is ready
([zero-downtime deployment](https://learn.microsoft.com/en-us/azure/container-apps/revisions#zero-downtime-deployment)),
and starts a replacement replica before maintenance moves traffic
([scale definition](https://learn.microsoft.com/en-us/azure/container-apps/scale-app#scale-definition)).
The budget counts both.

Staging, and prod until its server is sized:

| | | Why |
| ---: | --- | --- |
| **35** | user connections | `Standard_B1ms`: 50 total, less the 15 Azure reserves |
| **−2** | the migration job | DbUp applies one script at a time on `platform`, and the runtime-principal grant opens one more connection on `postgres` |
| **−3** | human sessions | the `Platform Developers` group (D93), during an investigation |
| **30** | left for the API | |
| **÷2** | replicas | the one replica, and a second during a deploy or platform maintenance |
| **15** | per replica | |

Dev's server also carries up to five pull request previews with an API of their own (D195), each
API one replica. Most use dev's `platform`; a preview whose schema differs from staging's has a
database of its own. A web-only preview has no API and holds no connection:

| | | Why |
| ---: | --- | --- |
| **35** | user connections | as above |
| **−2** | dev's migration job | as above |
| **−3** | human sessions | as above |
| **−6** | dev's API | two replicas during a deploy or platform maintenance, × 3 |
| **24** | left for previews | |
| **÷3** | per preview API | its one replica |
| **8** | preview APIs that fit | `preview-deploy.yml` refuses a sixth, which leaves 9 connections spare |

The spare 9 cover what the check cannot stop: a preview API's second revision while a push
redeploys it or during platform maintenance, its own database's migration (2) while its API still
runs, and a sixth preview API when two pull requests pass the check at once. They are why the
pool stays at 3 although dev's bare arithmetic allows 4. It is one constant for every environment,
so staging's 15 goes unused.

**One in-flight request holds one connection.** `PlatformScopeFactory` is scoped, and every
repository opens its scope on the context the container already handed out, so nothing opens
a second connection behind a request's back. So the replica serves 3 database-touching requests
at a time, and the rest wait on the Npgsql pool: a queue, not a refusal, until `Timeout` (15 s by
default) turns it into one. Nothing adds a replica under load, and a larger container adds CPU
and memory but no connections. A replica scaled to zero holds nothing, and an idle one hands its
connections back after Npgsql's idle lifetime (300 s by default), because the minimum pool size
is 0.

Staging and prod could take more, but no decision has been made. The levers:

| Lever | Effect |
| --- | --- |
| a pool size per environment | staging and prod get 15 while dev keeps 3; the constant becomes a choice by environment |
| fewer previews on dev | raises dev's bound: 6 at three previews, 10 at one |
| move off `Standard_B1ms` | every larger SKU allows at least 414 user connections, and the ceiling stops binding |

Until one is chosen, the pool stays at 3. Past the ceiling Postgres answers
`FATAL: sorry, too many clients already`, which is a 500 rather than a wait.

## Authenticating

**A `ConnectionStrings:Platform` with no password authenticates with an Entra access token;
one with a password is opened exactly as written.** There is no configuration key for the
choice: the absence of the password is the choice, so a connection string cannot say one thing
while a flag says another. A token login always runs `SSL Mode=VerifyFull`, whatever the string
says, because `Require` checks no hostname and a bearer token would go to whichever server
answered.

The token comes from `DefaultAzureCredential`, built by
`Api/Configuration/PlatformAzureCredential.cs`, the same credential and the same
`AZURE_CLIENT_ID` the Key Vault provider uses: a container carries one identity.
`ManagedIdentityDataSource` presents it through Npgsql's periodic password provider, and
`PlatformConnection.TokenAuthenticated` applies the pool settings and the session-pooling
assertions to it first, so the token path is not a way around them.

**Renewal runs every 3 minutes, and 15 seconds after a failure.** A token for
`https://ossrdbms-aad.database.windows.net/.default` lives anywhere between 5 and 60 minutes, so
the interval has to be safe against the 5-minute floor: at 3 minutes a cached token still has
2 minutes of life when a login presents it, and a failed renewal is retried 8 times inside that
margin. The provider runs on a timer, so a renewal adds no connection latency and leaves an
established connection alone; a password is read only when a physical connection is made.

## The four startup assertions

The first three make RLS silently ineffective and the fourth makes every request fail
identically, which is why all four fail startup rather than the first request.

| Assertion | Where | Fires when |
| --------- | ----- | ---------- |
| `Multiplexing` is off | `PlatformStartupChecks.VerifySessionPooling`, called from `PlatformConnection.SessionMode` | the configured connection string enables it |
| `No Reset On Close` is off | the same | the configured connection string enables it |
| `current_user` does not own `platform.person` | `PlatformStartupChecks.VerifyConnectedRoleAsync`, run by `ConnectedRoleStartupCheck` during host start | connected as `finobo_owner`, which holds DDL rights no request needs |
| a database access token can be acquired | `AccessTokenStartupCheck`, registered only on the passwordless path, **before** the connected-role check | the credential names no identity, or the identity cannot get a token for the database |

The token check exists because the periodic password provider is a timer: without it, a
missing token first shows up as a refused connection on the first request, from a revision the
startup probe has already passed. Running it ahead of the connected-role check makes the
message name `AZURE_CLIENT_ID` rather than a connection that would not open.

The first two are **rejected, not corrected**: forcing them off would leave a configuration
file that does not describe the running system, and nothing for a test to catch. The third
needs a connection, so it runs as an `IHostedService`. That is also the only placement an
in-process test host reaches: `WebApplicationFactory` applies its configuration callbacks while
the host is being built, after `Program.cs` has read the connection string and decided whether
to wire persistence.

`VerifyConnectedRoleAsync` opens a transaction of its own that carries no role, which is the
point of it: an armed tripwire refuses any command outside a transaction it recognises, and
`current_user` has to be read before any `set local role`, so the login role is what gets
checked.

**Persistence is wired only when `ConnectionStrings:Platform` is configured.** `/health` needs
no database, so `dotnet run` has to work without one; wiring persistence unconditionally
would make the connected-role assertion fail every host with no database.

## Composing the layer

`AddPlatformPersistence` is the host's one call, which keeps the provider choice inside
Infrastructure. **A port whose only implementation is a query is registered with persistence,
not with the module that owns the port.** Each implementation opens a `PlatformScope` in every
method, so it exists exactly where a database does; registered with its module, it would put a
descriptor in the container on hosts with no connection string. `IPersonDirectory` is
registered here rather than with the auth guards for the same reason.

- **The token data source is a singleton the container builds, and the context resolves it.**
  `AddDbContext`'s options callback asks the provider for it, so the container owns it and
  disposes it, stopping the renewal timer, when the host stops.
  `PlatformPersistenceStartupTests` holds this. The registration is absent on the password
  path.
- **The service-token store is registered as the verification half only**; mint, revoke and
  list are bound only by `AddServiceTokenAdministration`
  ([service tokens](../shared/service-tokens.md)).
- **`TimeProvider` goes in through `TryAdd`**, so the stamps this layer writes come from a
  substitutable clock, and a host that wired identity first keeps its instance.

## What a repository may log about a database failure

`DbFailure` is the only thing a repository reads a `PostgresException` through, and it logs
**SQLSTATE, message and hint, and nothing else.** Postgres puts the offending row values in
`Detail` (`Failing row contains (…)`), which on these tables is a customer's address, income
or debt, and it must never reach a log sink or Sentry. The field accessors are private, so a
catch reaches them only through `Failed`, which logs and returns the 500, or `Log`, for the
paths that do not 500. Its `Is` predicate is wide on purpose: `DbUpdateException` wraps what
`SaveChanges` produced, and `NpgsqlException` covers both a statement's failure and a
connection that never got that far.

## Re-scaffolding the DbContext

`PlatformDbContext.cs` and `Persistence/Entities/` are reverse-engineered from a live database
and **never hand-edited**. Value converters, relationship tweaks and anything else that would
be edited in go in `PlatformDbContext.Customizations.cs`.

`ScaffoldDriftTests` re-runs the scaffold on every `dotnet test`, against the harness
container, and fails when the result differs from what is committed. Its failure message names
a temporary directory holding the scaffold it produced, and copying `PlatformDbContext.cs` and
`Entities/` from there over `Persistence/` **is** the regeneration step.

**Take the committed file from the gate, not from a hand run.** `--schema platform` restricts
the tables only: `HasPostgresEnum` and `HasPostgresExtension` are emitted for the whole
cluster, so an enum or extension from another schema on a hand-picked server lands in the file,
and the gate then reports it on every run. No script here creates either. Run the command by
hand to look at a schema:

```bash
dotnet tool restore

dotnet dotnet-ef dbcontext scaffold \
  "Host=127.0.0.1;Port=8422;Database=postgres;Username=postgres;Password=postgres" \
  Npgsql.EntityFrameworkCore.PostgreSQL \
  --project src/FinoboPlatform.Infrastructure \
  --schema platform \
  --context PlatformDbContext \
  --context-dir Persistence \
  --output-dir Persistence/Entities \
  --namespace FinoboPlatform.Infrastructure.Persistence.Entities \
  --context-namespace FinoboPlatform.Infrastructure.Persistence \
  --no-onconfiguring \
  --force

# The scaffold writes UTF-8-with-BOM and CRLF and has no switch to stop it,
# which .editorconfig and `dotnet format --verify-no-changes` both reject.
find src/FinoboPlatform.Infrastructure/Persistence -name '*.cs' -print0 \
  | xargs -0 sed -i -e '1s/^\xEF\xBB\xBF//' -e 's/\r$//'
```

Against a database the harness would produce, those commands are a no-op, which is what the
gate asserts, and the scaffold prints no warning. Treat any warning as something to read.

`dotnet ef` commands that need a live context rather than a connection string
(`dbcontext info`, `dbcontext script`) resolve it through `PlatformDbContextFactory`, since a
class library has no host. Point it at a database with `FINOBO_PLATFORM_DB` or by passing the
connection string after `--`. It is passed in rather than read from configuration so a
design-time command cannot quietly run against the environment `appsettings.json` names.

## What the hand-written half configures

`PlatformDbContext.Customizations.cs` holds what the scaffold cannot know, which today is one
thing: `updated_at` on `platform.person`, `platform.loan` and `platform.property` is
`ValueGeneratedOnAddOrUpdate`. Each table has a `set_updated_at` BEFORE UPDATE trigger, so
Postgres owns the column, but a trigger is invisible to reverse engineering. Marked
store-generated, the value Postgres stamped is read back into the tracked entity, and an
application assignment is discarded rather than sent.

On `platform.person` that decides whether the statement runs at all. The `authenticated` UPDATE
grant covers five columns and excludes `updated_at`
(`20260616000000_initial_schema.sql:60`), so a sent value is a `42501`.
`PlatformRoundTripTests.Person_update_as_authenticated_discards_an_assigned_updated_at` holds
it. `platform.property` and `platform.loan` grant `authenticated` `select, update` on the whole
table (`:314`, `:430`), so the same regression there is silent, and
`Property_update_leaves_updated_at_to_the_trigger` asserts the read-back instead.

**This is not a guard against the column grant.** EF sends only the columns it considers
modified, and `Update(person)` marks every column modified: `created_at`, `email`, `phone`,
`auth_user_id`, `phone_confirmed_at`, `onboarding_completed_at` and `sessions_valid_from` are
outside the grant too. An `authenticated` write to `person` has to name the columns it may
touch. The last two matter most: the onboarding write window and the revocation floor each
read one, and each is worth only as much as the caller's inability to write it.
