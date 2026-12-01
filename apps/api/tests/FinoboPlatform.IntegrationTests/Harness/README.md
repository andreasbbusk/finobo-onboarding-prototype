# Test harness

A throwaway copy of the real database, raised in Docker for one test run. Tests
reach it through the same seams the application uses — nothing here is mocked.

## What a `dotnet test` run does

1. Starts one Postgres container.
2. Creates `harness_admin` and hands it the database, as the image's superuser.
   Only one test connects as the superuser again: `SchemaRunnerTests` needs `BYPASSRLS`
   to check that the role bootstrap strips it, and rolls its transaction back.
3. Runs the schema runner as `harness_admin` — the same executable a deployment
   runs, applying the same embedded scripts.
4. Gives `finobo_app` and `finobo_owner` passwords; the schema creates neither.
5. Runs the tests, then throws the container away.

With `FINOBO_HARNESS_SERVER` set, steps 1, 2 and 4 are replaced: the run creates a database
of its own on that server, logs in with two Entra identities, and drops the database at the
end. See
[the one switch](../../../../../docs/api/reference/integration-harness.md#the-one-switch-an-external-server).

## The files

| File                                        | Job                                                        |
| ------------------------------------------- | ---------------------------------------------------------- |
| `HarnessServer`, `HarnessTarget`            | The switch: the container by default, or an external server |
| `HarnessStack`                              | Starts the container, one connection string per role        |
| `ExternalServer`, `ExternalServerSettings`  | The external server, its two logins and its own database    |
| `ExternalLogin`, `RehearsalPasswordCredential` | One login's principal and credential; a password stand-in for rehearsals |
| `HarnessDatabaseName`                       | Names that database, and refuses `platform` and every other |
| `LoopbackHost`                              | Whether the server is this machine, the rehearsal password's condition |
| `HarnessImages`                             | The pinned tag, and which registry serves it                |
| `PlatformSchema`, `RecordingUpgradeLog`     | Calls the runner, so tests and deployments share one path; keeps what it logged |
| `ThrowawayDatabase`                         | An empty database for the tests that watch the runner work  |
| `PlatformDatabaseFixture`                   | Owns all of the above and builds the DI providers           |
| `PlatformDatabaseSuite`                     | The xunit collection — one container set per run, not per test |
| `PlatformDatabaseScopes`                    | `QueryAsAuthenticated` / `QueryAsServiceRole` helpers       |
| `PlatformGrants`, `PlatformPolicies`        | Take one grant or one policy away for one assertion         |
| `PlatformSubject`, `PlatformSeeding`        | A subject owning one row in every table that has a policy   |
| `PlatformPerson`                            | The pair of ids a subject carries: account and person        |
| `ExpiredAuthFlows`                          | Writes and reads `platform.auth_flow` rows past the stores   |
| `MailedInvites`                             | A live household invite through the port, with no mailer     |
| `LiveOnboardingHost`                        | The real API host, wired to these containers                |
| `RecordedRaadtilbolig`                      | Raadtilbolig at the socket: a token and M1's recorded rate quotes |
| `HarnessTenant`, `HarnessRegistration`      | A tenant this assembly signs tokens for, and its registration port |
| `UnreachableIdentityProvider`, `WrongCodeRegistration` | Identity ports that throw on any call, or refuse every code |
| `PlatformScaffold`, `ScaffoldOutput`        | Re-runs the EF scaffold for the drift gate, and its output  |
| `RepositoryLayout`                          | Finds the repository-relative paths the rest need            |

## Why the awkward parts

- **The `auth` schema comes from the runner's own bootstrap.** The historical schema
  scripts name four `auth.users` columns while they replay from empty, and `auth.uid()`
  is what every per-person policy reads, so the bootstrap creates both wherever no
  identity provider has. A later script drops the table again, so a finished database
  carries the function and no identity table.
- **`harness_admin` is `LOGIN NOSUPERUSER CREATEDB CREATEROLE` and nothing more**,
  because that is what a database administrator on Azure Database for PostgreSQL
  receives. It notably has no `BYPASSRLS`: a role model only a superuser could apply
  has to fail here rather than in a deployment.
- **Tests connect as `finobo_app`**, which owns nothing and inherits nothing. As the
  administrator they would pass by accident, and a helper that forgot to open a scope
  would succeed instead of failing.
- **`finobo_app`'s password is set without `login`.** Adding it would grant `LOGIN` as a
  side effect, and the assertion that `finobo_app` can log in would then measure the
  harness instead of the schema.
- **`finobo_owner` is given `login` here and nowhere else**, so the assertions about
  what an owner connection can see have a way in. Under forced row-level security it
  sees no rows at all, which is the point.
- **Every seeded row goes in through the seam the product writes it through**: the
  onboarding and calculator functions in a `service_role` scope, `append_consent_event`
  in an `authenticated` one, and the address cache through EF Core in a backend scope.
  So the harness cannot seed a row the application would be refused, and a revoked
  grant fails the seeding rather than passing the test.
- **`auth.users` is never written at all, and nothing needs it written.**
  `platform.person` carries no foreign key to it, so `NewPersonAsync` draws an account
  id locally and makes the person row through the provisioner the API calls. Nothing in
  the schema can tell that id from one an identity provider issued.

The long version — the runner, the role model, the registry seam — is in
[`docs/api/reference/schema-migrations.md`](../../../../../docs/api/reference/schema-migrations.md).
