# Devcontainer

A single root devcontainer for the whole monorepo: Node, pnpm, Turborepo,
the .NET 10 SDK, the Azure CLI with Bicep, and the editor toolchain — consistent
across macOS, Linux, and Windows (WSL2). This is the **supported onboarding path**.

The Azure CLI is there because `pnpm lint` needs it: `bicep/lint.sh` compiles every
template and fails when `az` is missing rather than skipping. A signed-in session is
a separate thing and does not survive a rebuild — `~/.azure` is not a persisted
volume, so `az login --use-device-code` is per-container. The tenant caps the token
at three hours anyway.

## What happens on open

- `post-create.sh` configures git and runs `pnpm install`.
- `post-start.sh` raises the Postgres container, seeds `apps/web/.env.local`
  (`API_URL`) and `apps/api/src/FinoboPlatform.Api/appsettings.Development.json`, and
  launches the web dev server in the background. The .NET backend is not started for
  you — run `dotnet run --project src/FinoboPlatform.Api` from `apps/api`. The database
  container is raised empty: export `FINOBO_APP_PASSWORD` and run `pnpm dev:infra` once
  to apply the schema and the seed. `pnpm dev:reset` throws the data away and does it
  again.

Forwarded ports: web `3000`, api `4001`, storybook `6006`, Postgres `8422` (keep in
sync with `docker-compose.yml`).

## Windows (WSL2 only)

1. Install WSL2 and a Linux distro.
2. Enable Docker Desktop's WSL integration for that distro.
3. Clone the repo **inside the Linux filesystem** (not under `C:\`).
4. Open it from the WSL shell with `code .`, then "Reopen in Container".

## macOS / Linux

Any Docker-compatible runtime (Docker Desktop, OrbStack, Rancher Desktop) plus
the VS Code Dev Containers extension. Open the repo and "Reopen in Container".

Native host development is allowed for advanced users, but the devcontainer is the
documented default.
