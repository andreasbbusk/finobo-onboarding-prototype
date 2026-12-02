# Finobo onboarding prototype

A runnable copy of a customer's onboarding to a refinancing offer: a TanStack Start web app over a
.NET 10 API and Postgres, with no external service behind it. Built for a bachelor report (EAAA,
PBA web development).

It is derived from Finobo's platform monorepo at staging `ada3162aa` (2026-12-01).

## What runs

```
apps/
  api/    .NET 10 solution: the only backend and the only database consumer
  web/    TanStack Start customer app: / (redirects to /onboarding) and the onboarding routes

packages/
  api-contracts/     API contracts: generated from apps/api/openapi.json, plus hand-written Zod
  brand/             logos, fonts and brand constants
  i18n/              Paraglide catalog (da/en)
  ui/                shared React components (Base UI + CVA + Tailwind)
  tokens/            design tokens
  pii-redaction/     the redaction rules the web's error reporting applies
  config-eslint/     shared ESLint config, including the architecture boundary rules
  config-typescript/ shared tsconfig bases

docs/         docs/api documents the backend
scripts/      local-database.sh: raises the Postgres container and applies the schema
```

The API serves twelve operations:

| Module | Operations |
| --- | --- |
| Address | `GET /address/search`, `POST /address/enrich` |
| Otp | `POST /otp/send`, `POST /otp/verify` |
| Onboarding | `POST /onboarding/lead`, `GET /onboarding/banks`, `POST /onboarding/fixed-expenses-estimate`, `POST /onboarding/calculate`, `POST /onboarding/economic-check` |
| Meetings | `GET /meetings/slots`, `POST /meetings/book` |
| Host | `GET /health` |

## How a request flows

```mermaid
flowchart LR
    Browser -- "httpOnly proof cookies<br/>after the OTP" --> Web["apps/web<br/>server functions and loaders"]
    Web -- "generated client<br/>proof cookies forwarded" --> API["apps/api<br/>.NET 10"]
    API -- "inside a PlatformScope" --> DB[("Postgres<br/>RLS")]
```

The browser never reaches the API or the database directly. The web app's server functions call
the client generated in `@finobo/api-contracts`, and `configureWebApiTransport` forwards the
phone-verified proof cookie. The only guard is that cookie: `POST /otp/verify` sets it, and
`/onboarding/calculate`, `/onboarding/economic-check` and `/meetings/book` require it. The API runs
each database call inside a `PlatformScope`, which makes row-level security apply. See the
[API reference](docs/api/) for the host, modules and database roles.

## Stand-ins for external services

Two settings keep the prototype self-contained:

- **`Otp:FixedCode`** is a four-digit code. Every OTP code is that value, and no SMS is sent:
  `LoggingSmsClient` is the only SMS client and logs the message. The tester types the fixed
  code.
- **`Raadtilbolig:Seeded=true`** answers the address provider (Cognito, `v3/autocomplete`,
  `v3/bolig`) from the embedded `homes.json`, a list of invented addresses. The real mapper,
  cache and bank suggestion run on those answers. Set it to `false` with Cognito credentials to
  use the real provider.

HubSpot is not configured. The bank list's daily HubSpot refresh fails, and the rows seeded into
`platform.bank` are served. The meetings stub books the two seeded consultants and mails no
invitation.

## Run it locally

Prerequisites: Node (see `.nvmrc`), pnpm (see `packageManager` in `package.json`), the .NET 10 SDK
and Docker.

```bash
pnpm install
export FINOBO_APP_PASSWORD=choose-a-password   # the API's database role gets this password
pnpm dev:infra                                 # Postgres on 8423, the schema and the seed
```

Start the API from `apps/api`, in its own terminal. It reads configuration from the environment,
and `--no-launch-profile` keeps the launch profile from setting the environment name:

```bash
cd apps/api
ASPNETCORE_ENVIRONMENT=Prototype \
ConnectionStrings__Platform="Host=127.0.0.1;Port=8423;Database=postgres;Username=finobo_app;Password=$FINOBO_APP_PASSWORD" \
OnboardingProof__Secret=dev-trusted-proxy-secret \
TrustedProxy__Secret=dev-trusted-proxy-secret \
Meetings__EmailKeySecret=any-local-value \
Otp__FixedCode=1234 \
Raadtilbolig__Seeded=true \
dotnet run --project src/FinoboPlatform.Api --no-launch-profile --urls http://localhost:4001
```

Then start the web app from the repo root and open <http://localhost:3000>:

```bash
pnpm dev:web
```

In development the web app defaults to `API_URL=http://localhost:4001`,
`WEB_APP_URL=http://localhost:3000` and the secret `dev-trusted-proxy-secret`, so the values above
need no `.env.local`. Check the API with `curl http://localhost:4001/health`.

Search for **Testvej 12** to try a seeded Aarhus address with registered loans. Enter **1234**
on the phone verification screen with the API settings above.

## Configuration

**`apps/api`** reads the environment (`__` separates a section from its key). These settings are
required:

| Setting | Holds |
| --- | --- |
| `ConnectionStrings__Platform` | the Postgres connection string, as the `finobo_app` role |
| `OnboardingProof__Secret` | signs the OTP challenge and the phone-verified proof; the web's `ONBOARDING_PROOF_SECRET` must equal it |
| `TrustedProxy__Secret` | proves a forwarded client IP came from the web app; the web's `TRUSTED_PROXY_SECRET` must equal it |
| `Meetings__EmailKeySecret` | keys the hash each booking attempt stores in place of the customer's email |
| `Otp__FixedCode` | the demo code, exactly four digits; unset, a random code is drawn and appears only in the API log |
| `Raadtilbolig__Seeded` | `true` serves the seeded homes |

**`apps/web`** reads these server-side variables: `API_URL`, `WEB_APP_URL`,
`TRUSTED_PROXY_SECRET` and `ONBOARDING_PROOF_SECRET`. Outside development all four are required,
and the two secrets must match the API's. Locally put them in `apps/web/.env.local`, not in the
shell. Error reporting and analytics stay off until `VITE_SENTRY_DSN` or
`VITE_POSTHOG_PROJECT_TOKEN` is set.

More, including the trap where the two proof secrets differ:
[`docs/setup/local-configuration.md`](docs/setup/local-configuration.md).

## Run the tests

From the repository root, run `pnpm test` for the web and shared packages.

Run `dotnet test FinoboPlatform.slnx` from `apps/api` with Docker running. The integration
suite starts a temporary Postgres and applies the same schema as the demo.

For browser tests, install Chromium and WebKit with
`pnpm --filter @finobo/web exec playwright install chromium webkit`, then run
`pnpm --filter @finobo/web test:e2e`. The suite recreates the `finobo-e2e` database, starts the API
and web build, and uses a fixed OTP and a RaadtilBolig fixture server. It runs all journeys on
mobile WebKit and the booking journey on desktop and mobile Chromium. Run one browser project with
`--project desktop` or `--project phone-webkit`. Failed runs keep traces in `apps/web/test-results/`.

The browser stack has separate ports and a separate volume from local development. Run one browser
suite at a time because runs share the test database. Use a separate checkout if the demo is running
because the suite rebuilds the API and web app.

## Database

One Postgres 17 container, `prototype-postgres`, declared in [`docker-compose.yml`](docker-compose.yml)
behind a compose profile and published on **8423**.

```bash
pnpm dev:infra        # raise the container, then apply the schema and the seed
pnpm dev:infra:down   # stop the container, keep the data
pnpm dev:reset        # drop the data volume first, then the same as dev:infra
```

The schema lives in `apps/api/tools/FinoboPlatform.Migrator/Sql/`. One .NET executable applies it
locally, in the test harness and in any hosted database. The seed is
`development_consultants.sql` (the two consultants the meetings stub books) and
`development_banks.sql` (the bank list). Read
[the schema runner](docs/api/reference/schema-migrations.md) before adding a script.

The runner connects as a non-superuser role with `CREATEROLE`, as it does on Neon, and the
`alter role finobo_app with password ...` step that `scripts/local-database.sh` runs works as that
owner.

## Planned hosting

Not set up yet. The plan is free tiers, with no Docker:

| Part | Host | Notes |
| --- | --- | --- |
| Web | Vercel | the four web variables above |
| API | Azure App Service F1 | `dotnet publish`, settings as environment variables, environment name `Prototype` |
| Postgres | Neon | run the Migrator against it with `--seed`, then set the `finobo_app` password |

## Adding an endpoint

The contract starts in C#. `dotnet build` writes the endpoint's shape into the committed
`apps/api/openapi.json`, `pnpm --filter @finobo/api-contracts generate` turns that into the
generated client and Zod schemas, and the web app calls the generated function from a
`createServerFn` handler. The module, `openapi.json`, the regenerated contracts and the consuming
web code change together.

See the [contract pipeline](docs/api/reference/contract-pipeline.md) for generation and
[API reference](docs/api/) for the modules and guards.

## Where to read next

| For | Read |
| --- | --- |
| .NET build and test setup | [Toolchain](docs/api/reference/toolchain.md) |
| Backend architecture | [API reference](docs/api/) |
| Every setting | [`docs/setup/local-configuration.md`](docs/setup/local-configuration.md) |
| Decision ids cited in code | [`docs/decisions.md`](docs/decisions.md) |
