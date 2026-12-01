# The schema runner

`tools/FinoboPlatform.Migrator` is a console executable that applies the `platform` schema to
a database. It is the only thing that does: a developer machine, the integration harness and a
deployment all run this executable over the same embedded SQL, and nothing applies the schema
during API startup.

Read this before adding a script, changing the role model, or wondering why a query that used
to see rows now sees none.

## What a run does

```mermaid
flowchart LR
    Runner["FinoboPlatform.Migrator"] --> Bootstrap["Bootstrap<br/>as the connecting administrator"]
    Bootstrap --> Schema["Schema scripts<br/>as finobo_owner, journalled"]
    Schema --> Harden["Hardening<br/>as finobo_owner, every run"]
    Harden --> Seed["Development seed<br/>as finobo_definer, opt-in"]
    Seed --> Invariant["Role-model assertion<br/>every run, never journalled"]
    Invariant --> PG[("Postgres")]
```

Five phases, in that order, each its own DbUp upgrade, because they do not all run as the same
role or against the same journal, and a preprocessor cannot tell one script from another.
`--grant-principal` adds a sixth step after all of them; see [Configuration](#configuration).
The bootstrap creates roles and grants memberships, which a schema owner may not do. The schema
and the hardening run under `set local role finobo_owner`, so every object is owned correctly
when it is created rather than re-owned afterwards.

Scripts are embedded resources under `Sql/`, applied in name order within a phase, one
transaction per script. A script that fails leaves no journal row and the process exits
non-zero, so the next run resumes at that script. The journal is `migration.applied_script`, a
schema of its own rather than `public`, so no application role can reach the record of a
deployment.

**The hardening and the assertion are not journalled**, and both read their targets out of the
catalogue. A table or definer function a later script adds is hardened by the next run without
anyone editing the hardening phase, which a journalled script could not do: it would already be
recorded as applied.

## The role model

| Role | Attributes | What it is for |
| --- | --- | --- |
| `finobo_owner` | `NOLOGIN` | owns the schema, every table and every non-definer function |
| `finobo_definer` | `NOLOGIN` | owns every `SECURITY DEFINER` function |
| `service_role` | `NOLOGIN NOINHERIT` | the backend scope |
| `authenticated` | `NOLOGIN NOINHERIT` | the caller scope |
| `finobo_app` | `LOGIN NOINHERIT` | what the API connects as locally, with `set true` memberships of the two scopes; on Azure the API identity holds the same memberships |

`anon` exists only while the scripts replay: the bootstrap creates it because the early
scripts grant to it, and `20260930120000_drop_dead_objects_and_anon.sql` revokes those grants
and drops it. It keeps the role only while another database on the same server still grants it
something, since roles are cluster-wide.

**No role in this model holds `BYPASSRLS`, and that is not an omission.** The attribute can only
be created or granted by a role that already holds it, and the administrator the runner
connects as does not: on Azure Database for PostgreSQL the Entra administrator, a managed
identity registered as one and `azure_pg_admin` all have `rolbypassrls = f`. Only the password
administrator login has it, and this platform keeps no database password.

So the backend's reach past a caller's own rows is a **policy**, not an attribute. Every
`platform` table carries `force row level security` and one permissive policy,
`"<table>: backend full access" for all to finobo_definer, service_role using (true) with check (true)`,
on top of the per-subject policies (`PolicyIsolationTests` pins the count).

- **`finobo_owner` sees nothing.** Forced row-level security removes the owner's exemption and
  the owner is named in no policy, so a connection as the owner reads an empty schema. A
  compromised owner connection is then worth less than a compromised application one.
- **The failure mode is silent.** A `SECURITY DEFINER` function whose owner falls outside the
  backend policy returns zero rows rather than raising. That is why the assertion below runs on
  every upgrade, and why `BackendPolicyTests` drops the policy on `person` and proves the read
  answers nothing.

## The assertion that runs every time

The last phase fails the run when any of these is false:

- every `platform` table has `relrowsecurity` and `relforcerowsecurity`;
- every `platform` table is owned by `finobo_owner`;
- every `platform` table has exactly one permissive `for all` policy naming exactly
  `finobo_definer` and `service_role`;
- `finobo_definer` can select, insert, update and delete on every `platform` table, because a
  policy reaches past a caller's rows but not past a missing GRANT;
- every `SECURITY DEFINER` function in `platform` is owned by `finobo_definer`;
- no role in the model holds `BYPASSRLS`.

It runs again on a database where nothing was left to apply, so it checks that the hardening
before it did its job. `SchemaInvariantTests` asserts four of the six from the other side; the
owner of the schema's own definer functions and the definer's table privileges are held by this
script alone. `SchemaRunnerTests` checks the owner only for one probe function added later, and
asserts it is re-owned to `finobo_definer` without editing the hardening phase.

The hardening logs a line per table it is about to repair, naming what is missing. A table with
none of the three properties (row-level security enabled, forced, and the backend policy) has
not been through the phase yet, which is normal for one a script has just created, and stays
quiet. A table carrying some of them has drifted. The severe drift is a missing
`relrowsecurity`, which turns row-level security off and lets every grant-holder see every row.

## Adding a script

Drop it in `Sql/Schema/` with a sortable filename. A table it creates is hardened by the next
phase, so there is nothing to add there, provided the script runs through the runner and so
creates the table as `finobo_owner`. `SchemaScriptsTests` pins the script count, so a file that
stops being embedded fails rather than quietly not running.

A script that replaces an existing `SECURITY DEFINER` function does it after `reset role`.
Once a database is hardened, `finobo_definer` owns the function, and `finobo_owner` holds
that role without `inherit`, so the replace fails with `42501` everywhere except on an empty
database. `20260908120000_person_owned_identity_state.sql` and
`20260929120000_split_calculator_run.sql` are the examples.

`20260909120000_revocation_floor_and_auth_flow.sql` is the example for a new table.
`platform.auth_flow` gets a `kind` closed by a check constraint, an `on delete cascade` foreign
key to `platform.person`, an index on `(person_id, kind)`, and **no grant and no policy for
`authenticated`**: the `alter default privileges` in the initial schema gives `service_role` its
privileges, and the run gives the table forced row-level security and the backend policy. A
table whose only policy is the backend one needs a deny note in `PolicylessTables`, and the
script's table comment carries the same reason.

Two rules came out of the scripts that followed it:

- **Relaxing a `not null` needs a constraint, not a comment.** When `secret_hash` became
  nullable, a check constraint started requiring the credential each kind carries, so an
  `email_change` row cannot be written without the digest that is its whole point.
- **One rule, one constraint.** `20260911140000_auth_flow_one_constraint.sql` merged the kind
  check and the per-kind credential check into `auth_flow_kind_credential_chk`, whose `case`
  names every kind and ends in `else false` (D160). With two constraints, the `else` had to stay
  `true`: a row violating both got whichever name Postgres chose, and a new kind had to drop and
  re-add both. A new kind is now one `when` row in its own script.

Two things the SQL may not do:

- **`create event trigger`.** It succeeds on Flexible Server, but the assertion replaces what
  one was for, and a trigger that repairs a schema hides the mistake that needed repairing.
- **`drop schema … cascade`.**

### A migration must work with the release running in prod

**A script must leave the schema in a shape the release currently running in prod can still use.**
A release migrates first and deploys the API second (`release-environment.yml`), so the old API
runs on the new schema until the new revision serves. If the new revision fails to start, the
previous revision keeps serving, on the new schema, and
[rolling back](../../build-infra.md#rolling-back) puts an earlier release's code on it without
migrating. There are real users, so none of those windows may break a request.

- **Add first, remove later.** A script adds tables, columns, functions and policies. Removing
  what they replace is a later PR, merged only after the release that stopped using the old
  shape is running in prod. A new check, unique index or narrower grant or policy on a table the
  old code writes is a break too: add it only after the code stops doing what it forbids.
- **Never edit an applied script. A change is a new script.** The runner journals by name and
  never reruns one, so an edit reaches new databases and never prod. CI's `api-test` fails a pull
  request into `staging` that edits, renames or deletes a script in `Sql/Bootstrap/` or
  `Sql/Schema/` that its base already holds. A pull request into any other base, such as an
  integration branch, is not checked, since that branch holds scripts no persistent database has
  run; the ship PR into `staging` is. In a native GitHub stack the base is the trunk, so a slice
  is checked and a script added by a lower, unmerged layer counts as applied: edit it there.
- **The hardening and the role-model assertion run on every release**, and are not journalled, so
  a change to them follows the same rule: no tightening the running release cannot take.
- **A rename or a type change takes three PRs.** The first adds the new name or type, and the code
  writes both and still reads the old. The second copies the existing rows across and moves the
  reads; it merges only once the release running in prod writes both, so no row written in between
  is missed. The third drops the old one, once nothing running reads or writes it.
- **A new `not null` column needs a default**, so the old code's inserts still succeed.
- **A replaced function (`create or replace`) keeps its signature and result shape.** A new shape
  gets a new name.

## Configuration

| Variable | Meaning |
| --- | --- |
| `ConnectionStrings__Platform` | a complete connection string; what a developer machine and the harness use |
| `Migrator__Host` | the server, for a token-authenticated connection |
| `Migrator__Database` | the database on it |
| `Migrator__ManagedIdentityClientId` | the identity whose access token is the password |
| `Migrator__ManagedIdentityPrincipal` | the database principal's name, which is the login |

The connection string wins where both are set. The managed-identity form builds a `VerifyFull`
TLS connection with no password and renews the token before it expires, through
`Infrastructure/Persistence/Connection/EntraDatabaseToken`, which the API's own connection uses
too ([the data layer](data-layer.md#authenticating)). **The client id and the principal name
are different strings**: the token is requested for the one, and the server matches the login
against the other.

```bash
dotnet run --project tools/FinoboPlatform.Migrator -- --seed
dotnet run --project tools/FinoboPlatform.Migrator -- --grant-principal id-dev-platform-api
```

`--seed` applies the development data, one service token and complete rows for the stub scheduler's two consultants,
and is never on by default.
`--grant-principal` gives a login the memberships `finobo_app` holds (`inherit false, set true`
on both scopes). It runs **after** the phases, because the roles it grants are the bootstrap's,
and on a cluster nothing has been applied to, granting first answers `42704`.

**Where the login is missing, it is created the way the server can authenticate it.** On Azure
that is `pgaadauth_create_principal`, detected with
`to_regprocedure('pgaadauth_create_principal(text, boolean, boolean)')`, because a managed
identity cannot log in as a role the server did not register. That step runs in the server's
`postgres` database, not the one being upgraded, because Azure installs the `pgaadauth`
functions there only
([connect with managed identity](https://learn.microsoft.com/en-us/azure/postgresql/security/security-connect-with-managed-identity)).
Run from `platform`, the detection would find nothing, and because `azure_pg_admin` exists the
runner raises, naming the database, rather than create a plain role `pg_hba` would refuse for a
token login (`28000`). An existing plain
role that `pgaadauth_list_principals(false)` does not list is dropped and registered afresh.
That function's first column is read by position, because the server names it `rolname` where
the documentation says `rolename`. Where neither `pgaadauth` nor `azure_pg_admin` exists,
locally and in the harness, a plain `create role … login` is correct.

## Why a DbUp runner and not EF Core migrations

Three facts decided it (D167). Most of the schema's SQL is functions, policies, grants, roles
and triggers that no model can generate, so under EF Core it would sit verbatim inside
`migrationBuilder.Sql()`. The repository is database-first: `PlatformDbContext` is scaffolded
from the database and a drift test keeps it so, and reverse engineering carries none of the
check constraints, so EF Core migrations would mean going code-first and deleting that gate.
And the two phases that run on every deployment, plus the roles a run switches between, have no
EF Core equivalent. Grate is the revisit, not EF Core: re-run the comparison if `SchemaUpgrade.cs`
passes 120 code lines or a third unjournalled phase appears.

## What is not covered

The managed-identity path cannot run without an Azure server: `EntraDatabaseToken` is
unit-tested against a scripted credential, `MigratorSettings` against a scripted environment,
and the `pgaadauth` branch against stand-in functions in one probe database playing `postgres`.
A real token, a principal Azure registered, and the grant order on an empty cluster are proved
by the deployments: the migrations job has run this path against dev and staging.
