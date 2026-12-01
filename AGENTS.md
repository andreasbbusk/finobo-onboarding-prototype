# AGENTS.md — onboarding prototype

Guidance for coding agents and reviewers. This is the shared contract for how the repo is
structured and what must never be violated. Per-area `AGENTS.md` files add local rules.

## What this is

A runnable prototype of a Danish refinancing customer's onboarding: a TanStack Start web app
over a .NET 10 API and Postgres. It runs on its own, with no external services, for a bachelor
report. A Turborepo on pnpm workspaces.

```
apps/        api (.NET 10 backend, the only backend)
             web (TanStack Start customer app)
packages/    api-contracts · brand · i18n · pii-redaction · ui · tokens · config-eslint · config-typescript
scripts/     local-database.sh, the database step behind dev:infra and dev:reset
docs/        docs/api documents the backend; decisions.md resolves the D, N and E ids cited in code
```

`apps/web` serves `/`, which redirects to `/onboarding`, and the onboarding routes.

## The backend

`apps/api` is a **.NET 10** solution (`FinoboPlatform.slnx`), ASP.NET Core and C#. It holds no
TypeScript and has no pnpm script: it is outside the workspace, so `dotnet` drives it from
`apps/api` ([commands](apps/api/AGENTS.md#commands)).

One module per folder in `apps/api/src/FinoboPlatform.Api/Modules/`; `apps/api/openapi.json` lists
every operation:

| Module | Operations |
| --- | --- |
| Address | `GET /address/search`, `POST /address/enrich` |
| Otp | `POST /otp/send`, `POST /otp/verify` |
| Onboarding | `POST /onboarding/lead`, `GET /onboarding/banks`, `POST /onboarding/fixed-expenses-estimate`, `POST /onboarding/calculate`, `POST /onboarding/economic-check` |
| Meetings | `GET /meetings/slots`, `POST /meetings/book` (a stub scheduler books the seeded consultants) |
| Calculators | no endpoint: the refinancing engine's startup and its request and response types, which Onboarding calls |
| (host) | `GET /health` |

The only credential is the phone-verified proof cookie that `POST /otp/verify` sets. There are no
sessions and no accounts.

Decision ids in code and docs (the D, N and E numbers) resolve in [`docs/decisions.md`](docs/decisions.md).
Layout, the enforced layering rule and the toolchain traps: [`apps/api/AGENTS.md`](apps/api/AGENTS.md).
How each module and shared mechanism works: [`docs/api/`](docs/api/README.md).

The prototype replaces two external dependencies with seeded stand-ins, so nothing leaves the machine:

- **OTP:** `Otp:FixedCode` makes every code the same four digits, and `LoggingSmsClient` logs the message instead of sending it ([`otp.md`](docs/api/modules/otp.md)).
- **Addresses:** `Raadtilbolig:Seeded=true` answers the address provider from invented homes at the HTTP socket, so the real mapper, cache and bank suggestion run unchanged ([`address.md`](docs/api/modules/address.md#seeded-mode)).

HubSpot is not configured. The bank list's daily HubSpot refresh therefore fails, and the seeded
`platform.bank` rows are served.

## Non-negotiable architecture rules

Below, **"the backend"** means `apps/api`. The rules are about the boundary, not the language.

1. **Strict API-first.** The backend is the only place business workflows, authorization,
   persistence and external integrations live.
2. **One contract boundary.** `apps/web` consumes the API only through `@finobo/api-contracts`
   (Zod schemas, inferred types, route constants). Use `z.infer<>`, never hand-duplicated DTOs. An
   endpoint change regenerates its contract in the same change:
   `pnpm --filter @finobo/api-contracts generate`.
3. **No direct data dependencies outside the backend.** A client app or shared package never
   depends on a database driver or a storage SDK. It asks the backend.
4. **No cross-app imports.** Apps never import sibling apps. Share via `packages/*`.
5. **No client → backend imports.** Go through `@finobo/api-contracts`.
6. **The API validates request AND response** against the contracts. ASP.NET Core does not validate
   responses, so contract tests against the committed `openapi.json` plus non-Production
   middleware hold it; there is no per-request response validation in production
   ([contract enforcement](docs/api/reference/contract-enforcement.md)).

ESLint (`@finobo/config-eslint/boundaries`) catches rules 3 and 4 at the import, but its list of
drivers and SDKs is not exhaustive, so review holds the category. The one exception to rule 5:
`packages/pii-redaction` bundles `apps/api`'s redaction rules through a JSON import. Don't weaken
the rules to make code pass — fix the code.

### The layering

`Api` hosts, `Core` owns domain and ports, `Infrastructure` implements the ports, and `Calculator`
is pure arithmetic over `System.*`. A reference that breaks this fails the build
([the reference rule](apps/api/src/AGENTS.md#the-reference-rule)). Keep `Core` and
`Infrastructure` for genuinely cross-cutting concerns; they are not a dumping ground for feature
logic.

## Agent config: AGENTS.md and .agents/skills

Claude Code, Codex and Cursor read `AGENTS.md` natively, so every instruction goes in an
`AGENTS.md` and the repo has no `CLAUDE.md`. Claude Code and Cursor also load a subdirectory's
`AGENTS.md` when they work on a file there; Codex reads the files from the repo root down to its
working directory.

**Put an instruction in the `AGENTS.md` nearest the code it governs.** This file holds only what
applies to the whole repo. Never `.claude/rules/`: Codex and Cursor do not read it. Each app's or
package's `AGENTS.md` ends with a `Nested AGENTS.md` index of the files below it, because Codex
reads only the root-to-cwd chain; keep it current when you add or remove one.

Never add a `CLAUDE.md` or `CLAUDE.local.md`: Claude Code reads `AGENTS.md` only when neither
exists, so one silently replaces every `AGENTS.md`. `pnpm check:agent-docs` fails on either, on a
nested `AGENTS.md` missing from its index, on a broken relative link or anchor in a tracked doc,
and on the `.claude/skills` link ([`.agents/AGENTS.md`](.agents/AGENTS.md)).

The prototype runs without project MCP servers. If project MCP configuration is added, declare
the same servers in `.mcp.json`, `.cursor/mcp.json` and `.codex/config.toml`.

### Nested AGENTS.md

Each of these indexes the files below it. Before editing a file, open the `AGENTS.md` of each
folder on the path to it, following each nested index down to the most specific one, and apply its
rules.

- [`apps/api/AGENTS.md`](apps/api/AGENTS.md): the .NET backend: layout, commands, toolchain.
- [`apps/web/AGENTS.md`](apps/web/AGENTS.md): the TanStack Start web app and its TanStack Intent skills.
- [`packages/api-contracts/AGENTS.md`](packages/api-contracts/AGENTS.md): the generated and hand-written contract halves.
- [`packages/ui/AGENTS.md`](packages/ui/AGENTS.md), [`packages/tokens/AGENTS.md`](packages/tokens/AGENTS.md), [`packages/i18n/AGENTS.md`](packages/i18n/AGENTS.md): the shared UI, tokens and translations.
- [`.agents/AGENTS.md`](.agents/AGENTS.md): how project skills are stored and reached by each agent.

## Toolchain

- pnpm (`packageManager` in package.json) · Node (`.nvmrc`), each pinned only there · Turborepo · TypeScript (strict, via `@finobo/config-typescript`)
- ESLint + Prettier (via `@finobo/config-eslint`), not Biome
- .NET 10 SDK for `apps/api`, pinned by `apps/api/global.json`; Turborepo does not run it, so run `dotnet` directly
- i18n: Paraglide; catalog (da/en) in `@finobo/i18n`
- Postgres 17 in Docker locally

## Commands (run from root)

```
pnpm install
pnpm dev:infra      # raise Postgres on 8423, apply the schema and the seed   pnpm dev:reset | dev:infra:down
pnpm dev:web        # the web app on http://localhost:3000   (pnpm dev runs the same)
pnpm build          # turbo build     pnpm typecheck | lint | test
pnpm --filter @finobo/web test:e2e   # browser journeys against the real stack (Docker + .NET)
pnpm check:agent-docs                # AGENTS.md indexes and doc links
```

`dev:infra` raises the `prototype-postgres` container that `docker-compose.yml` declares and
applies the schema with `apps/api/tools/FinoboPlatform.Migrator`; `dev:reset` removes the data
volume first. Export `FINOBO_APP_PASSWORD` first. How to run the API and web together, and every
setting: [`README.md`](README.md) and [`docs/setup/local-configuration.md`](docs/setup/local-configuration.md).

`apps/api` is not a pnpm workspace package, so no `--filter` reaches it. Its `dotnet` commands
are in [`apps/api/AGENTS.md`](apps/api/AGENTS.md#commands).

## Build for now

Simplicity over complexity. Build what this change needs today, not what we might need later.

- Write only code that has a caller in the same change.
- No speculative retries, cleanup jobs, fallbacks, stand-ins, options or extension points "for
  later". Add one when a failure has been seen, or when a recorded decision needs it now.
- Complexity a real requirement asks for stays: idempotency, a call budget, PII hygiene, locking.
  The rule is against code nobody calls yet.

## Code principles

These hold for every file you write or change: code, scripts, config and docs. The
`code-principles-typescript` and `code-principles-csharp` skills add only their language's rules.
Reasons and examples: [`docs/conventions/code-principles.md`](docs/conventions/code-principles.md).

- **One source per fact.** A version pin, name, URL or setting lives in one file; config and docs read or link to it, never restate it. A string naming something external (property, route, header) is one constant, tests included. A block that must change with another copy is shared at its second copy; similar lines are fine.
- **Names** say what a thing holds (`loans`, `personId`, `workDir`), never the verb, a metaphor or `data`/`result`/`items`; booleans read as predicates. Shell variables too.
- **Comments say why only**, in one or two lines: no history, provenance or essays; in tests only for a non-obvious why.
- **No member without a caller** in this change (field, option, parameter, layer); one job per unit, no "and" in its name; a helper used by one class is private to it; overlapping types merge; tests cover each behaviour once.
- **Validate at trust boundaries:** request input, env and external responses are parsed against a schema where they enter, never cast or assumed.

## Conventions

- Comments and docs in English.
- Analytics: the API captures every outcome (state changes, anything it decides), the browser only
  what the API cannot see (views, clicks, abandons). One sender per event, never both (D199). Both
  stay off until a PostHog project token is set.
- Layouts are fluid. A hardcoded width, height or off-scale value (`w-[26rem]`,
  `text-[28px]`) without a comment saying why blocks review. Rules and the Tailwind scale:
  [`docs/design/layout.md`](docs/design/layout.md).
- A change that adds or changes an endpoint touches the API module, its `openapi.json`, the
  regenerated contract and the consuming web code together.
