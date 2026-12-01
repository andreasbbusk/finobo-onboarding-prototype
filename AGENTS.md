# AGENTS.md — Finobo monorepo

Guidance for coding agents and reviewers. This is the shared contract for how the
repo is structured and what must never be violated. Per-area `AGENTS.md` files add
local rules.

## What this is

A Turborepo (pnpm workspaces) for a business-critical Danish fintech platform,
optimized for a 2-engineer team: strict backend control, shared typed contracts,
high type-safety, low accidental complexity.

```
apps/        api (.NET 10 backend — the only backend)
             web (TanStack Start customer app) · storybook
packages/    api-contracts · brand · i18n · pii-redaction · ui · tokens · config-eslint · config-typescript
             hubspot-workflows (custom code HubSpot runs, pasted in by hand)
scripts/     local-database.sh — the database step behind dev:infra and dev:reset
bicep/       Azure infrastructure — the whole platform, self-contained
```

`bicep/` is deliberately not under `apps/api/`: it provisions the database, the API and the web
app and wires them together, so it belongs to none of them. Nothing in `apps/` or `packages/`
refers into it, and it refers to them only by parameter. It owns **every** deploy — the
container image tag is a Bicep parameter, so there is no second mechanism updating revisions
behind the templates' back.

## The backend — read this before touching it

`apps/api` is a **.NET 10** solution (`FinoboPlatform.slnx`), ASP.NET Core and C#,
and it is the **only** backend. It serves the whole product surface: one module per folder in
`apps/api/src/FinoboPlatform.Api/Modules/`, and `apps/api/openapi.json` lists every
operation.

There is no TypeScript in it at all, and no `dev:api` script — it is outside the
pnpm workspace, so `dotnet` drives it directly, from `apps/api`; the commands are in
[`apps/api/AGENTS.md`](apps/api/AGENTS.md#commands).

**PLAT-330 deleted `apps/api-fastify`** (the TypeScript/Fastify app the product used
to run on), and the Supabase stack is gone too. A reference to either, or to a deleted
`plans/` document, is stale: fix it when you are in the file. Decision ids in code and
docs (the D, N and E numbers) resolve in [`docs/decisions.md`](docs/decisions.md).

The Entra mail router (`FinoboPlatform.EntraMailRouter`) is part of the backend: a second host
in the same solution that mails Entra's one-time codes. Entra is its only caller, so it has no
contract in `@finobo/api-contracts`; rule 2 covers what clients call.

`apps/web` makes every API call through the generated client
(`@finobo/api-contracts/generated/client`) and takes every request and response shape from
`generated/`. `packages/api-contracts/shared` keeps only what the spec cannot carry;
[`packages/api-contracts/AGENTS.md`](packages/api-contracts/AGENTS.md) describes the split.

Layout, the enforced layering rule and the .NET toolchain gotchas:
[`apps/api/AGENTS.md`](apps/api/AGENTS.md). How each module and shared mechanism works:
[`docs/api/`](docs/api/README.md).

### There are real users

Prod serves real users and holds real data: bookings arrive daily. Be careful with it.

What still holds: local databases and dev hold no real data, so `pnpm dev:reset` and destructive
schema changes are fine there, and the clean design still beats a compatibility layer for its own sake.

What does not: **a migration must work with the release currently running in prod.** A release
migrates first and deploys second, so the old API runs on the new schema, and a rollback puts old
code on it. Add first, remove in a later PR; a rename takes three steps (add the new and write both,
copy the old rows and read the new, drop the old once nothing uses it). See
[the schema runner](docs/api/reference/schema-migrations.md#a-migration-must-work-with-the-release-running-in-prod).

## Non-negotiable architecture rules

Below, **"the backend"** means `apps/api`. The rules are about the boundary, not the
language.

1. **Strict API-first.** The backend is the only place business workflows,
   authorization, persistence, and external integrations live.
2. **One contract boundary.** Clients (web, admin) consume the API only
   through `@finobo/api-contracts` (Zod schemas + inferred types + route
   constants). Use `z.infer<>`, never hand-duplicated DTOs. An endpoint change regenerates
   its contract in the same PR: `pnpm --filter @finobo/api-contracts generate`.
3. **No direct data or identity dependencies outside the backend.** Rule 1 at the
   import boundary: a client app or shared package never depends on a database
   driver, a storage SDK or an identity SDK. It asks the backend.
4. **No cross-app imports.** Apps never import sibling apps. Share via `packages/*`.
5. **No client → backend imports.** Go through `@finobo/api-contracts`.
6. **The API validates request AND response** against the contracts; `dotnet test` runs the
   contract tests that hold it ([contract enforcement](docs/api/reference/contract-enforcement.md)).

ESLint (`@finobo/config-eslint/boundaries`) catches rules 3 and 4 at the import, but rule 3's
list of drivers and SDKs is not exhaustive, so review holds the category. The one exception to
rule 5: `packages/pii-redaction` bundles `apps/api`'s redaction rules through a JSON import.
Don't weaken the rules to make code pass — fix the code.

## Agent config: AGENTS.md and .agents/skills

Claude Code (2.1.277 and later), Codex and Cursor all read `AGENTS.md` natively, so every
instruction goes in an `AGENTS.md` and the repo has no `CLAUDE.md`. Claude Code and Cursor
also load a subdirectory's `AGENTS.md` when they work on a file there; Codex reads the files
from the repo root down to its working directory.

**Put an instruction in the `AGENTS.md` nearest the code it governs.** This file holds only
what applies to the whole repo; a rule about one app, package or folder goes in that folder's
`AGENTS.md`, so it loads exactly when that code is touched and costs nothing otherwise. Never
`.claude/rules/`: Codex and Cursor do not read it (enforced by `pnpm check:agent-docs`). Because Codex reads only the root-to-cwd
chain, each app's or package's `AGENTS.md` ends with a `Nested AGENTS.md` index of the files
below it; keep it current when you add or remove one. `pnpm check:agent-docs` (CI's
`workspace-check`) enforces that and the rules marked so below; its header lists every check.

Never add a `CLAUDE.md` or `CLAUDE.local.md`, not even a personal, gitignored one (a tracked one fails `pnpm check:agent-docs`). Claude
Code reads `AGENTS.md` only when neither exists in the working directory or above it, so a
single one silently replaces every `AGENTS.md` for that session. It does not read
`AGENTS.local.md` either. Keep Claude-only personal notes in `~/.claude/CLAUDE.md`, which
does not count.

MCP servers can't be shared through `AGENTS.md`, since each agent has its own format. They are
declared once per agent: `.mcp.json` (Claude Code), `.cursor/mcp.json` (Cursor) and
`.codex/config.toml` (Codex). All three carry the same servers (enforced by `pnpm check:agent-docs`).

Sentry is the exception to this and to the shared skills: its skills and MCP server come from Sentry's official
plugin, a one-time install per person per agent, so nothing about Sentry lives in the repo.

- Claude Code: `claude plugin install sentry@claude-plugins-official` — the devcontainer runs this
- Cursor: Cursor Settings → Plugins → add `getsentry/plugin-cursor`
- Codex: `codex plugin marketplace add getsentry/plugin-codex`, then `codex plugin add sentry@sentry-plugin-marketplace`
- Grok: `grok plugin install getsentry/plugin-grok --trust`

### Nested AGENTS.md

Each of these indexes the files below it. Before editing a file, open the `AGENTS.md` of each folder on the path to it, following each nested index down to the most specific one, and apply its rules.

- [`apps/api/AGENTS.md`](apps/api/AGENTS.md): the .NET backend: layout, commands, toolchain.
- [`apps/web/AGENTS.md`](apps/web/AGENTS.md): the TanStack Start web app and its TanStack Intent skills.
- [`apps/storybook/AGENTS.md`](apps/storybook/AGENTS.md): Storybook for `@finobo/ui`.
- [`packages/api-contracts/AGENTS.md`](packages/api-contracts/AGENTS.md): the generated and hand-written contract halves.
- [`packages/ui/AGENTS.md`](packages/ui/AGENTS.md), [`packages/tokens/AGENTS.md`](packages/tokens/AGENTS.md), [`packages/i18n/AGENTS.md`](packages/i18n/AGENTS.md): the shared UI, tokens and translations.
- [`packages/hubspot-workflows/AGENTS.md`](packages/hubspot-workflows/AGENTS.md): custom code for HubSpot workflow actions, pasted into HubSpot by hand.
- [`.agents/AGENTS.md`](.agents/AGENTS.md): how project skills are stored, vendored and reached by each agent.

## Choosing a model

Use the cheapest model that does the job, in every agent. The stronger tiers cost more per
token, and most docs and mechanical work gains nothing from them.

| Work | Tier |
| --- | --- |
| Docs (rewrites, trims, link and count fixes), comment wording, moves, renames and other mechanical sweeps, read-and-list inventories | mid (Claude Sonnet) |
| Code (C#, SQL and migrations, TypeScript features), and review where a missed reasoning error ships a bug: security, RLS, auth, data loss | strong (Claude Opus) |
| Anything | top (Claude Fable) only after the strong tier has failed at it; say so when you use it |

An agent that delegates names the model for each subagent and matches it to that
subagent's work, not to its own. In Claude Code a subagent spawned without a model runs on
Sonnet, so code work passes `model: "opus"`. A fork always runs on the parent's model, so an
Opus or Fable session doesn't fork docs work. Codex and Cursor choose models in their own
settings and follow the same table.

## Toolchain

- pnpm (`packageManager` in package.json) · Node (`.nvmrc`), each pinned only there (enforced by `pnpm check:agent-docs`) · Turborepo · TypeScript (strict, via `@finobo/config-typescript`)
- ESLint + Prettier (via `@finobo/config-eslint`) — not Biome
- .NET 10 SDK for `apps/api`, pinned by `apps/api/global.json`, installed by the
  devcontainer. CI covers it in the `api-test` job of `ci.yml` (`contracts-check` runs no
  .NET step; it regenerates the TypeScript contracts and gates drift), but Turborepo does
  not — locally, run `dotnet` directly.
- i18n: Paraglide; catalog (da/en) in `@finobo/i18n`
- Auth: Microsoft Entra External ID (behind the backend); clients hold a session in
  httpOnly cookies

## Commands (run from root)

```
pnpm dev            # all apps        pnpm dev:web | dev:storybook
pnpm build          # turbo build     pnpm typecheck | lint | test
pnpm dev:infra      # raise the database, then the schema runner   pnpm dev:reset
pnpm --filter @finobo/web test:e2e   # browser journeys against the real stack (Docker + .NET)
```

`dev:infra` raises the Postgres container `.devcontainer/docker-compose.yml` declares and
applies the schema with `apps/api/tools/FinoboPlatform.Migrator`; `dev:reset` removes the
data volume first. One runner applies that schema locally, in the test harness and in
Azure. Export `FINOBO_APP_PASSWORD` first — see
[`docs/setup/local-configuration.md`](docs/setup/local-configuration.md).

`apps/api` is not a pnpm workspace package, so no `--filter` can reach it and a script
pointing at it could only fail. Its `dotnet` commands are in
[`apps/api/AGENTS.md`](apps/api/AGENTS.md#commands).

## Build for now

Simplicity over complexity. Build what this change needs today, not what we might need later.

- Write only code that has a caller in the same PR. That holds for every slice of a split too: a
  model grows with its callers, one slice at a time (`stacked-pull-requests` skill).
- No speculative retries, cleanup jobs, fallbacks, stand-ins, options or extension points "for
  later". Add one when a failure has been seen, or when a recorded decision needs it now, and say
  which in the PR.
- One change per PR. The size ceiling is in the `pull-request` skill
  ([`.agents/skills/pull-request/SKILL.md`](.agents/skills/pull-request/SKILL.md)).
- A task too big for one PR is split into sub-tasks with nested branches by the agent, up front
  (`stacked-pull-requests` skill).
- A plan or brief that proposes future-proofing names the concrete present need, or drops it.
- Complexity a real requirement asks for stays: idempotency, a call budget, PII hygiene, locking.
  The rule is against code nobody calls yet.

## Code principles

These hold for every file you write or change, whatever its type: code, scripts, workflows,
Dockerfiles, Bicep, config and docs. The `code-principles-typescript` and `code-principles-csharp`
skills add only their language's rules. Reasons and examples:
[`docs/conventions/code-principles.md`](docs/conventions/code-principles.md).

- **One source per fact.** A version pin, name, URL or setting lives in one file; workflows, Dockerfiles, config and docs read or link to it, never restate it. A string naming something external (property, route, header) is one constant, tests included. A block that must change with another copy is shared at its second copy; similar lines are fine.
- **Names** say what a thing holds (`loans`, `personId`, `workDir`), never the verb, a metaphor or `data`/`result`/`items`; booleans read as predicates. Shell variables too.
- **Comments say why only**, in one or two lines: no history, provenance or essays; in tests only for a non-obvious why.
- **No member without a caller** in this change (field, option, parameter, layer); one job per unit, no "and" in its name; a helper used by one class is private to it; overlapping types merge; tests cover each behaviour once.
- **Validate at trust boundaries:** request input, env and external responses are parsed against a schema where they enter, never cast or assumed.

## Conventions

- A `ci.yml` job's `id` and `name:` are the same `{surface}-{verb}` (enforced by
  `pnpm check:agent-docs`). Never name a job after a CLI.
  Surfaces: `workspace` (Turbo graph), `api`, `web`, `admin`, `contracts`, `infra` (`bicep/`), `repo`. See
  [`.github/workflows/ci.yml`](.github/workflows/ci.yml).
- A workflow file is named after its `name:` (enforced by `pnpm check:agent-docs`).
- Comments and docs in English.
- Analytics: the API captures every outcome (state changes, anything it decides), the browser only
  what the API cannot see (views, clicks, abandons). One sender per event, never both. Rule and
  reasons: [`docs/posthog.md`](docs/posthog.md#how-the-web-side-works) (D199).
- Layouts are fluid. A hardcoded width, height or off-scale value (`w-[26rem]`,
  `text-[28px]`) without a comment saying why blocks review. Rules and the Tailwind
  scale: [`docs/design/layout.md`](docs/design/layout.md).
- Keep the backend's cross-cutting layer for genuinely cross-cutting concerns
  only; it must not become a feature-logic dumping ground. That is
  `FinoboPlatform.Core` / `FinoboPlatform.Infrastructure`.
- The devcontainer is the supported onboarding path (see `.devcontainer/`).
- A plan lives in `plans/` only while its work is open. The PR that finishes the work
  moves the lasting why into `docs/` and deletes the plan.
- Prose that says "apps/api" meaning "the backend" now reads correctly, since there
  is only one. What is left to distrust is prose describing `apps/api` as
  **TypeScript** — a path like `apps/api/src/modules/…` is the Fastify layout under
  the directory name it used to occupy, and points at nothing. Fix those when you
  are in the file; don't sweep them.
