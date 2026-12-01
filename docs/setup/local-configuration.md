# Local configuration

What the API and the web app need before they run, and what each gap looks like if you skip it.
The commands that use these values are in the root [`README.md`](../../README.md#run-it-locally).

## The API

The API reads its configuration from the environment (`__` separates a section from its key). It
also reads `src/FinoboPlatform.Api/appsettings.Development.json` when `ASPNETCORE_ENVIRONMENT` is
`Development`; that file is **gitignored** and copied from the tracked
`appsettings.Development.example.json`. The prototype's environment name is `Prototype`, which
reads no such file, so every value comes from the environment.

| Setting | Where it comes from | Left empty |
| ------- | ------------------- | ---------- |
| `ConnectionStrings__Platform` | the `finobo_app` role on your database; the password is the one `pnpm dev:infra` set from `FINOBO_APP_PASSWORD` | no persistence is registered, so every database-backed route answers 500. A **wrong** password fails the host at start: `ConnectedRoleStartupCheck` cannot log in as `finobo_app` |
| `OnboardingProof__Secret` | any string; the web's `ONBOARDING_PROOF_SECRET` must equal it | no codec is registered, so the OTP routes fail to resolve. Only `Development` and `Test` fall back to `TrustedProxy__Secret` |
| `TrustedProxy__Secret` | the web's `TRUSTED_PROXY_SECRET` (`dev-trusted-proxy-secret` in development) | the forwarded client IP is not trusted, and rate limiting keys on the web server's address |
| `Meetings__EmailKeySecret` | any string; it only keys the hash each booking attempt stores in place of the email | `POST /meetings/book` answers 500 |
| `Otp__FixedCode` | exactly four digits, for example `1234` | a random code is drawn per send, and it appears only in the API log. Anything else than four digits fails the host at start |
| `Raadtilbolig__Seeded` | `true` serves the seeded homes | the real provider is called, and without `Raadtilbolig__CognitoClientSecret` `/address/search` answers 502 |

`LoggingSmsClient` is the only SMS client. It logs each message with the recipient masked, so the
code is in the API log whether or not `Otp__FixedCode` is set.

**`HubSpot__AccessToken` stays unset.** The API then sends nothing to HubSpot, and the bank list's
daily refresh from HubSpot fails. `GET /onboarding/banks` serves the rows in `platform.bank`, which
the seed fills ([the bank list](../api/modules/onboarding.md#get-onboardingbanks)).

**The calculator needs no setting.** `Calculators:Refinancing` in the tracked `appsettings.json`
carries the whole market: the benchmark rate (4 %), the 80 % lending limit, the zone uplifts and
`UseRaadtilboligRates`, which is `false`, so the calculator prices from the configured rate and
never asks the address provider for rates. A missing market setting fails the host at start.

**Sentry and PostHog stay off** until `Sentry__Dsn` or `Analytics__ProjectToken` is set.

## The web app

The web app reads `apps/web/.env.local` ([`.env.example`](../../apps/web/.env.example) lists the
variables). Put values there, not in the shell: Turborepo does not pass shell variables to Vite.

| Variable | Holds | Development default |
| -------- | ----- | ------------------- |
| `API_URL` | the API's base URL, no trailing slash and no path | `http://localhost:4001` |
| `WEB_APP_URL` | the app's own public origin, which the CSRF check accepts | `http://localhost:3000` |
| `TRUSTED_PROXY_SECRET` | must equal the API's `TrustedProxy__Secret` | `dev-trusted-proxy-secret` |
| `ONBOARDING_PROOF_SECRET` | must equal the API's `OnboardingProof__Secret` | `TRUSTED_PROXY_SECRET` |

Outside development and test all four are required.

**The onboarding proof secret has to be the same on both sides, and each side falls back
differently.** In development the web signs with `ONBOARDING_PROOF_SECRET`, falling back to
`TRUSTED_PROXY_SECRET` and then to `dev-trusted-proxy-secret`
([`apps/web/src/lib/env.ts`](../../apps/web/src/lib/env.ts)). The API verifies with
`OnboardingProof__Secret`; only in `Development` and `Test` does it fall back to
`TrustedProxy__Secret` (`PlatformIdentityStartup.ProofSecret`). Set both API secrets to the web's
value, as the README's command does. If the two sides differ, the OTP succeeds, the proof fails
verification, and the browser is bounced back to `/onboarding` while the API logs only 200s.

## The database

**The local database is one Postgres container plus the schema runner.**
[`docker-compose.yml`](../../docker-compose.yml) declares it on 8423 with a named volume, behind a
compose profile, so only `pnpm dev:infra` raises it.
[`scripts/local-database.sh`](../../scripts/local-database.sh) then connects as the image's
superuser `postgres`, applies the schema with the runner, seeds the two consultants and the bank
list, sets `finobo_app`'s password from `FINOBO_APP_PASSWORD`, and rewrites
[`docs/database-erd.md`](../database-erd.md) from that database. **Export that variable, or the
script stops and says so.** `pnpm dev:reset` removes the volume, so the role loses its password
every time, and any value the script could fall back to would be a committed credential.

**A second local database beside the first** takes two variables, which the compose file and
`local-database.sh` both read:

| Variable | Default | Moves |
| -------- | ------- | ----- |
| `PROTOTYPE_DB_PORT` | `8423` | the loopback port the container publishes and the script's migrator connects to |
| `PROTOTYPE_DB_CONTAINER` | `prototype-postgres` | the container name, which the script `docker exec`s into |

Export both for `pnpm dev:infra`, `pnpm dev:infra:down` and `pnpm dev:reset` alike, and change
`Port=` in the connection string to match.

**There is no database console.** Reach the database with
`docker exec -it prototype-postgres psql --username postgres`.

**A hosted database** (Neon) takes the same runner. Point `ConnectionStrings__Platform` at it as
its owner role, run the Migrator with `--seed`, then set the password of `finobo_app` as that
owner (`alter role finobo_app with password '...'`). The owner needs `CREATEROLE`, not superuser
([the role model](../api/reference/schema-migrations.md#the-role-model)).

## Launch profile and test hosts

`Properties/launchSettings.json` is tracked, so nothing local belongs in it. Besides
`applicationUrl` (`http://localhost:4001`, the only place that port is configured), it sets
`ASPNETCORE_ENVIRONMENT` to `Development`. `dotnet run --no-launch-profile` ignores it, so the
environment name comes from your shell. A key set in both resolves from the launch profile, never
from the JSON ([why](../api/reference/toolchain.md#configuration-sources-and-test-hosts)).

**Pin every new test host to `PlatformEnvironments.Test`.** An unpinned
`WebApplicationFactory<Program>` reads `appsettings.Development.json`, and then passes or fails
on whether the developer's database is up. Do not export a connection string as a shell
variable instead: it reaches the build-time host, and `dotnet build` then fails whenever that
database is down.
