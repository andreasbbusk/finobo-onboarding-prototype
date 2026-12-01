# Finobo monorepo

The Finobo platform, a Danish fintech product: one .NET backend, a TanStack Start customer
app, and the packages they share, in a Turborepo on pnpm workspaces.

This file gets you running and tells you where to read next. The rules for working in the
repo (architecture boundaries, commands, toolchain) are in [`AGENTS.md`](AGENTS.md), and
each app and package has its own `AGENTS.md` beside its code.

## Repo structure

```
apps/
  api/          .NET 10 solution: the only backend and the only database consumer
  web/          TanStack Start customer app
  storybook/    Storybook for @finobo/ui

packages/
  api-contracts/     API contracts: generated from apps/api/openapi.json, plus hand-written Zod
  brand/             logos, fonts and brand constants, synced into each app
  i18n/              Paraglide catalog (da/en)
  ui/                shared React components (Base UI + CVA + Tailwind)
  tokens/            design tokens
  config-eslint/     shared ESLint config, including the architecture boundary rules
  config-typescript/ shared tsconfig bases

bicep/        Azure infrastructure for the whole platform
docs/         ADRs, runbooks and team docs; docs/api/ documents the backend
scripts/      local-database.sh: raises the Postgres container and applies the schema
```

## Getting started

### Devcontainer

The devcontainer is the supported path: every developer gets the same Node, pnpm,
.NET SDK and editor toolchain.

**Prerequisites:** Docker Desktop (or OrbStack / Rancher Desktop on macOS), and VS Code
with the [Dev Containers](https://marketplace.visualstudio.com/items?itemName=ms-vscode-remote.remote-containers)
extension.

1. Clone the repo.
2. Open it in VS Code.
3. Accept "Reopen in Container" (or run **Dev Containers: Reopen in Container**).

What happens by itself:

- `post-create.sh` runs `pnpm install` and configures git.
- `post-start.sh` raises the Postgres container, seeds `apps/web/.env.local` and
  `apps/api/src/FinoboPlatform.Api/appsettings.Development.json` from their examples, and
  starts the web dev server in the background.

What does not, and why:

- **The schema.** Applying it sets the `finobo_app` role's password, which has to match the
  one in `appsettings.Development.json`, and no script can derive it. Export
  `FINOBO_APP_PASSWORD`, then run `pnpm dev:infra` once per database.
- **The API.** It is outside the pnpm workspace and needs its settings filled in first. From
  `apps/api`, run `dotnet run --project src/FinoboPlatform.Api`, then check
  `http://localhost:4001/health`.

Forwarded ports:

| Service   | Port |
| --------- | ---- |
| Web app   | 3000 |
| API       | 4001 |
| Storybook | 6006 |
| Postgres  | 8422 |

> **Windows:** clone inside the Linux filesystem (not `C:\`), enable Docker Desktop's WSL2
> integration, and open the folder with `code .` from the WSL shell.

### Native

```bash
# Prerequisites: Node (see .nvmrc), pnpm (see packageManager in package.json), .NET 10 SDK, Docker (for Postgres),
# Caddy (pnpm dev installs it with Homebrew; see HTTPS dev domains below)
pnpm install
export FINOBO_APP_PASSWORD=…   # the finobo_app password from appsettings.Development.json
pnpm dev:infra                 # raise Postgres, then apply the schema and the dev seed
pnpm dev                       # the TypeScript apps; the API runs with dotnet, as above
```

### HTTPS dev domains (`*.finobo.dev`)

On a native setup, `pnpm dev`, `pnpm dev:web` and `pnpm dev:storybook` start
[Caddy](https://caddyserver.com) beside the apps, so each one is also served over trusted HTTPS.
Public DNS points every `*.finobo.dev` name at `127.0.0.1`, so the names work on any machine with
no hosts-file edits. `http://localhost:<port>` keeps working.

**Upgrading an existing setup.** If `apps/web/.env.local` sets `WEB_APP_URL`, change it to
`https://app.finobo.dev` and restart the dev command. The CSRF check accepts only that origin for
the HTTPS host, so with the old `http://localhost:3000` every server function there answers 403.

| URL                            | Service   | Upstream         |
| ------------------------------ | --------- | ---------------- |
| `https://app.finobo.dev`       | Web app   | `localhost:3000` |
| `https://storybook.finobo.dev` | Storybook | `localhost:6006` |
| `https://api.finobo.dev`       | API       | `localhost:4001` |

Any other name answers 404 from Caddy. The API host answers 502 until you start the API with
`dotnet run`, because `pnpm dev` doesn't start it.

**First run.** [`scripts/dev.sh`](scripts/dev.sh) (through `scripts/caddy.sh`) installs Caddy with Homebrew if it is missing.
Caddy then creates its own local certificate authority and asks for your macOS password once, to
add the CA to the keychain. Later runs ask nothing. Each machine has its own CA, and no
certificate or key is shared or committed. If you cancel the prompt, the next dev command asks
again. Caddy keeps running after the dev command stops, so a second dev command (`dev:storybook`
beside `dev:web`) or the devcontainer shares it; `caddy stop` ends it.

**Adding a service.** Add a matcher and a `handle` block to the root
[`Caddyfile`](Caddyfile), which is the only place where hostnames are mapped to ports. If the app
runs on Vite, also add `.finobo.dev` to its `server.allowedHosts`:

```caddyfile
@docs host docs.finobo.dev
handle @docs {
	reverse_proxy localhost:4100
}
```

**Devcontainer.** `*.finobo.dev` resolves to the host, so Caddy runs there, in front of the
forwarded ports: the devcontainer's `initializeCommand` ([`.devcontainer/init.cjs`](.devcontainer/init.cjs))
runs [`scripts/caddy.sh`](scripts/caddy.sh) on the host before the container starts. On macOS it
installs Caddy if needed and, the first time, asks for your password in a macOS dialog. Caddy
keeps running after the container stops; `caddy stop` ends it. If a forwarded port lands on a
different number because the usual one is taken on the host, that host answers 502. On a Linux
host nothing is started; use the forwarded `localhost` ports.

**Windows (WSL).** The browser runs on Windows, so `caddy.sh` runs Caddy there too, from WSL, as
`caddy.exe`, both for the devcontainer and for `pnpm dev` in WSL. The first time, it installs
Caddy with `winget`; WSL only sees the new `caddy.exe` after a restart, so run `wsl --shutdown` and
reopen the devcontainer (or rerun `pnpm dev`) when it says so. Windows then asks once, in its own
dialog, to trust Caddy's CA. Caddy stays running on Windows, in a hidden console of its own;
`caddy.exe stop` ends it. Starting Caddy from WSL is tested on a Windows machine. The first-run
install and the trust dialog are not tested yet
([PLAT-1083](https://finobo-aps.atlassian.net/browse/PLAT-1083)).

**Troubleshooting**

- _Port 443 or 2019 is already in use._ Another Caddy, or another proxy, is holding the port. The
  script prints the process; stop it (`brew services stop caddy`, or end the `caddy run`) and
  start the dev command again.
- _`app.finobo.dev` doesn't resolve._ Some routers drop DNS answers that point to
  `127.0.0.1` (DNS rebind protection; a FRITZ!Box does this by default). Allow `finobo.dev` as
  an exception in the router, or switch to the `1.1.1.1` DNS server. Check it with
  `dig +short app.finobo.dev`.
- _Firefox warns about the certificate._ Firefox ignores the macOS keychain by default. Set
  `security.enterprise_roots.enabled` to `true` in `about:config`, or install NSS
  (`brew install nss`) and restart the dev command so Caddy can add its CA to Firefox's store.
- _The app breaks only in your browser._ In dev, Vite serves each source file at its own URL, and
  ad blockers drop some of them (uBlock blocks `/src/lib/analytics/events.ts`). Add `finobo.dev`
  to the blocker's trusted sites. Production bundles the files, so this is dev-only.
- _Linux._ Install Caddy with your package manager. To let it listen on 443 without root, run
  `sudo setcap cap_net_bind_service=+ep $(which caddy)`.
- _Caddy's own output_ goes to `.turbo/caddy.log`.

## How a request flows

```mermaid
flowchart LR
    Browser -- "httpOnly cookies<br/>finobo_at, finobo_rt" --> Web["apps/web<br/>server functions and loaders"]
    Web -- "generated client<br/>Bearer token from the cookie" --> API["apps/api<br/>.NET 10"]
    API -- "inside a PlatformScope" --> DB[("Postgres<br/>RLS")]
    API -.-> Entra["Entra External ID"]
```

The browser never holds the access token, and neither the browser nor the web app reaches
the database or the identity tenant. The web app's server functions call the client
generated in `@finobo/api-contracts`, and `configureWebApiTransport` attaches the token from
the cookie. The API validates the token and runs each database call inside a
`PlatformScope`, which is what makes row level security apply. The web side is written up in
[`apps/web/AGENTS.md`](apps/web/AGENTS.md), the backend's layout in
[`apps/api/AGENTS.md`](apps/api/AGENTS.md), and each module and shared mechanism in
[`docs/api/`](docs/api/).

## Configuration

**`apps/api`** reads JSON configuration, not a dotenv file. The gitignored
`src/FinoboPlatform.Api/appsettings.Development.json` holds the per-developer values, and
`appsettings.Development.example.json` beside it has the same keys with the secrets blank.
Four need filling in for the product to work end to end: the `finobo_app` password,
`TrustedProxy:Secret`, the tenant's Graph certificate and the address provider's secret.
Where each comes from is in
[`docs/setup/local-configuration.md`](docs/setup/local-configuration.md).

**`apps/web`** reads `.env.local`, and [`apps/web/.env.example`](apps/web/.env.example)
explains every variable. The onboarding proof secret the web signs with and the one the API
verifies with must be the same, and each side falls back differently when it is unset. A
mismatch spends the OTP and then sends the customer back to `/onboarding`, and the same page
has the combination that works. The web app has no database or identity-tenant variables,
because it reaches neither.

## Database

One Postgres 17 container, declared in `.devcontainer/docker-compose.yml` behind a compose
profile, so only `pnpm dev:infra` and `post-start.sh` raise it. It publishes 5432 on
**8422**, which stays clear of the ports Windows Hyper-V and WSL2 reserve.

```bash
export FINOBO_APP_PASSWORD=…   # the finobo_app password from appsettings.Development.json
pnpm dev:infra                 # raise the container, then apply the schema and the dev seed
pnpm dev:infra:down            # stop the container, keep the data
pnpm dev:reset                 # drop the data volume first, then the same as dev:infra
```

`pnpm dev:reset` recreates the volume, so `finobo_app` loses its password every time. That
is why the script sets it from `FINOBO_APP_PASSWORD` and refuses to run without it.

There is no database console and no mail catcher. Reach the database with
`docker exec -it finobo-postgres psql --username postgres`. The API sends two codes itself,
the email-change mail and the OTP text, and with `Resend:ApiKey` or `InMobile:ApiKey` left
empty, Development logs them instead of sending them. Sign-up and reset codes come from
Entra, as real mail.

The schema lives in `apps/api/tools/FinoboPlatform.Migrator/Sql/`, and one .NET executable
applies it locally, in the test harness and in Azure. Read
[the schema runner](docs/api/reference/schema-migrations.md) before adding a script.

## Adding an endpoint

The contract starts in C#. `dotnet build` writes the endpoint's shape into the committed
`apps/api/openapi.json`, `pnpm --filter @finobo/api-contracts generate` turns that into the
generated client and Zod schemas, and the web app calls the generated function from a
`createServerFn` handler, which starts with `verifySession()` when the route needs a
session. The module, `openapi.json`, the regenerated contracts, the Bruno request and the
consuming web code change in one PR, and CI fails when `openapi.json` or the generated
files drift from the code.

How the generation works and what it cannot express:
[`packages/api-contracts/AGENTS.md`](packages/api-contracts/AGENTS.md). How existing modules
are built, with their guards and rate limits: [`docs/api/`](docs/api/).

## Where to read next

| For | Read |
| --- | --- |
| Rules, commands and toolchain | [`AGENTS.md`](AGENTS.md) |
| The backend | [`apps/api/AGENTS.md`](apps/api/AGENTS.md), [`docs/api/`](docs/api/) |
| Why .NET and Azure | [`docs/adr/ADR-platform-dotnet-azure.md`](docs/adr/ADR-platform-dotnet-azure.md) |
| CI, branches and releases | [`docs/build-infra.md`](docs/build-infra.md) |
| How CI/CD works, for the whole team | [CI/CD pipeline: how we build, release and preview](https://finobo-aps.atlassian.net/wiki/pages/viewpage.action?pageId=76840961) (Confluence) |
| Azure infrastructure | [`bicep/README.md`](bicep/README.md) |
| How the platform behaves, for the whole team (Danish) | [`docs/platform-oversigt.md`](docs/platform-oversigt.md), [`docs/platform-flows.md`](docs/platform-flows.md) |
| Service-token rotation | [`docs/service-tokens.md`](docs/service-tokens.md) |
| PostHog | [`docs/posthog.md`](docs/posthog.md) |
| Code review | The `finobo-review` skill (`/finobo-review`), which reads the scoped `AGENTS.md` files |
