# AGENTS.md — apps/web (TanStack Start)

This file defines the architecture, conventions, and guardrails for the customer web app. Coding agents must follow these rules in every code generation, refactoring, and review task.

## TanStack Intent

Versioned TanStack skills ship **inside installed `@tanstack/*` packages**. The root
`package.json#intent.skills` is the allowlist (plus `exclude` for noisy
transitives). Discover with `pnpm dlx @tanstack/intent@0.5.6 list`. Before
editing Start / Router / server-fn code, load the matching skill from the
`tanstackIntent` block in the nearest `AGENTS.md`: this file, `src/routes/` or
`src/features/`. The blocks list only the skills this app's code needs and pin the
Intent CLI version, so every run loads the same thing; bump the pin on purpose. If
`intent install` writes a block back at the top of the root `AGENTS.md`, split it
into these files again.

Do **not** install Intent blocking hooks (`intent hooks install`). They gate
every edit until an `intent load` is observed and are too aggressive for this
.NET + TanStack Start monorepo. Claude Code, Codex and Cursor use these
`AGENTS.md` blocks only.

Vendored skills in `.agents/skills/` (pinned by `skills-lock.json`) are a
separate collection. TanStack Router/Start guidance comes from Intent. There
is no Next.js app — do not follow `next/*` or `@sentry/nextjs` skills.

<!-- intent-skills:start -->

```yaml
tanstackIntent:
  - id: "@tanstack/react-start#react-start"
    run: "pnpm dlx @tanstack/intent@0.5.6 load @tanstack/react-start#react-start"
    for: "React bindings for TanStack Start: createStart, StartClient, StartServer, React-specific imports, re-exports from @tanstack/react-router, full project setup with React, useServerFn hook."
```

<!-- intent-skills:end -->

---

## Stack

- **Framework:** TanStack Start (Vite + Nitro v2 `node-server`). File routes in `src/routes/`. Do not switch to `nitro` 3.0.0 — its Vite 8 / Rolldown production server deadlocks on `fetch(req, { viteEnv: "ssr" })` and breaks CJS interop (`tslib`). Use `@tanstack/nitro-v2-vite-plugin` + `nitropack` until a later _stable_ Nitro 3 (not nightly/beta) is proven.
- **Backend access:** **API-first** — the web app talks ONLY to the HTTP API at `API_URL`, typed through `@finobo/api-contracts`. It holds **no database client** and never accesses the database or the identity tenant directly.
- **Server state / caching:** TanStack Query v5. Route loaders call `ensureQueryData`; route components use `useSuspenseQuery` / `useLoaderData`.
- **UI state:** Zustand (wizard field persistence only — not the source of truth for the current onboarding step).
- **Auth:** Bearer tokens issued by the API, stored in **httpOnly cookies**; refreshed in Start request middleware (`src/lib/auth/refresh-session.ts`).
- **Validation:** Zod request schemas from `@finobo/api-contracts` — always, no raw TypeScript-only validation at boundaries.
- **Forms:** TanStack Form + Zod
- **Styling:** Tailwind CSS v4 + `@finobo/tokens` + `@finobo/ui`. Layouts are
  fluid; a hardcoded size without a comment saying why blocks review. Rules and
  the Tailwind scale: [`docs/design/layout.md`](../../docs/design/layout.md).
- **i18n:** Paraglide JS via the Vite plugin; catalog in `@finobo/i18n` (da + en). **No URL prefixes.** The app is Danish only for now: the strategy is `baseLocale` alone, so `en` is compiled but never served and there is no language switcher.
- **Linting / Formatting:** ESLint (`@finobo/config-eslint/tanstack-start`) + Prettier
- **Agent skills:** TanStack Intent (the `tanstackIntent` block at the top of this file). Before editing Start / Router / `createServerFn` code, run the matching load command. Do not follow Next.js skills.

### Code quality (DRY)

For all TypeScript/React in this app, follow "Code principles" in the [root `AGENTS.md`](../../AGENTS.md#code-principles) and [`.agents/skills/code-principles-typescript/SKILL.md`](../../.agents/skills/code-principles-typescript/SKILL.md); they apply in full here; don't restate them. Ground the abstract DRY rule with these concrete patterns:

- A constant or derived value owned by one module (e.g. `lib/steps.ts`'s step order) is **imported**, never redeclared in a store or component.
- A UI pattern implemented twice (e.g. fixed-length digit input → `CodeInput.tsx`) is **extracted** before the second copy ships.
- A numeric/business limit enforced by a `@finobo/api-contracts` schema (e.g. `refinancingCalculatorRequestLoansMax` from `generated/zod`) is **imported** as a named constant, never re-typed as a literal in the component.

---

## Language

All code comments, inline documentation, and config descriptions must be written in **English**.

---

## Architecture: how data flows

```
Browser
  │  (httpOnly session cookie: finobo_at / finobo_rt)
  ▼
Start server functions + route loaders     ← the only place that holds the token
  │  generated client attaches `Authorization: Bearer <access token>` (read from cookie)
  ▼
apps/api (.NET)     ── validates token, runs business logic under RLS ──►  Postgres
```

- The browser never sees the access token (httpOnly) and never calls the database or the backend directly.
- All server-to-API calls use the generated client from `@finobo/api-contracts`, configured by the web-owned transport.
- Token refresh happens in Start **request middleware** (`src/start.ts`) so both document requests and server-fn POSTs see a fresh access token. JWT `exp` only — do not call `/auth/me` to time refresh.
- Custom `createStart` **must** register `createCsrfMiddleware` (filtered to `handlerType === 'serverFn'`). Start only auto-installs CSRF when `src/start.ts` is absent.
- After a refresh, write cookies on the response **and** expose the new access token on the same request via `runWithAccessToken` (`access-token-override.ts`).
- **There is one backend, and it is .NET.** `API_URL` points at the **.NET host on 4001** (`apps/api`), which serves the whole product surface.
- **`API_URL` is used verbatim.** It includes the mount point; `getApiBaseUrl()` appends nothing (decision D89), which keeps the published paths identical to the `*_ROUTE` constants in `@finobo/api-contracts`. The .NET host publishes at the root, so the value carries no prefix.
- **Stack accuracy:** verify framework/stack claims in this file against actual `package.json` and imports before asserting them. This doc is a cross-agent (Cursor + Claude Code) source of truth; a wrong claim — assuming `apps/api` is TypeScript is the one to watch; it is C# — steers all future generations toward the wrong idioms.

---

## Directory Structure

```
apps/web/src/
├── routes/
│   ├── __root.tsx                 # html document, QueryClientProvider, head
│   ├── index.tsx                  # / → /dashboard if signed in, else /onboarding
│   ├── healthz.ts                 # GET /healthz — liveness, no API
│   ├── _auth/                     # pathless chrome for login / signup / forgot-password
│   ├── _app/                      # pathless: verifySession + AppShell
│   └── onboarding/                # public onboarding
├── features/[feature]/
│   ├── [feature].functions.ts     # createServerFn — call the API via apiFetch
│   ├── [feature].actions.ts       # thin wrappers: fn({ data }) for existing call sites
│   ├── [feature].queries.ts       # TanStack Query queryOptions factories
│   ├── [feature].store.ts         # optional — Zustand when the feature needs client state
│   ├── hooks/
│   ├── lib/
│   └── components/
├── lib/
│   ├── api/configure-transport.ts # wires apiFetch (@finobo/api-contracts/client), server-only
│   ├── auth/                      # cookies, refresh middleware, verifySession
│   ├── query/client.ts            # QueryClient factory (provider lives in __root)
│   └── env.ts                     # Zod-validated env (API_URL, VITE_*)
├── start.ts                       # createStart({ requestMiddleware }) — CSRF + refresh
└── router.tsx                     # getRouter() + routeTree.gen.ts
```

`routeTree.gen.ts` is generated by the Vite plugin and committed so CI typecheck
does not need a Vite run. Do not hand-edit it.

---

## Environment Variable Rules

| Type                  | Prefix  | Example           |
| --------------------- | ------- | ----------------- |
| Server-only           | (none)  | `API_URL`         |
| Public (browser-safe) | `VITE_` | `VITE_SENTRY_DSN` |

`API_URL` is the base URL of the backend, **mount point included** (no trailing slash). It is used verbatim, and the .NET host publishes at the root, so nothing is appended and the value carries no path. All env validated with Zod in `lib/env.ts`. There are **no database or identity-tenant env vars** in this app.

**Locally, put these values in `apps/web/.env.local`, not in your shell.** `pnpm dev:web` runs through Turborepo in its default strict env mode, and the `dev` task declares no `env` or `passThroughEnv`, so a shell-exported `API_URL`, `TRUSTED_PROXY_SECRET` or `ONBOARDING_PROOF_SECRET` never reaches Vite (`turbo run dev --filter=@finobo/web --dry=json` reports `passthrough: null`); Vite reads `.env.local` from disk itself. A pass-through entry is deliberately not added: the devcontainer loads a copy of `.env.local` into the container environment at creation, and Vite ranks existing process variables above `.env` files, so that stale copy would then override later edits to the file.

---

## Testing

| Kind | Where | What it covers |
| ---- | ----- | -------------- |
| Integration | `src/**/tests/` (Vitest + Node) | Server-fn collaborators with a mocked API: `apiFetch`, `verifySession`, redirects, search-param validation, `ActionResult` mapping. |
| Unit | `src/**/tests/` (Vitest + Node) | Pure `lib/` helpers: step order, formatters, cookie decode. |
| Journey | `e2e/<suite>/*.spec.ts` (Playwright) | A customer's path through a feature in a real browser, against the real web build, the real .NET API and a fresh Postgres. |

**Green CI means:** BFF auth wiring is correct (cookies, `/auth/me` redirects, `apiFetch` error mapping), and onboarding and auth routing cannot silently skip a gate. It does **not** mean every form or component is covered. `packages/ui` owns presentational tests and `apps/api` owns business and endpoint tests. Do not re-test those here.

Rules:

- Vitest specs sit in a `tests/` folder beside the source (`lib/auth/tests/verify-session.test.ts`). Shared harness lives in `src/test/`, which Vitest does not pick up as specs.
- Vitest specs mock `apiFetch` (or `fetch`) and never boot the API.
- `pnpm test` runs Vitest only. Journeys have their own rules and how-to in [`e2e/AGENTS.md`](e2e/AGENTS.md), including what to update when an onboarding step changes.
- Do not add React Testing Library unless a feature helper is genuinely UI-stateful and is not a `@finobo/ui` primitive.
- Do not invoke `createServerFn` in Vitest. Test the plain functions the handlers call (`verifySession`, `mapApiError`, `parseOnboardingSearch`). Server-fn wrappers stay thin.


---

## Anti-Patterns — Never Do These

- ❌ Import `next/*` or `@sentry/nextjs`. Sentry in this app is `@sentry/react` + `@sentry/node` (`sentry-browser.ts` / `sentry-node.ts`). The Sentry plugin's `sentry-instrument` skill (`references/sdks/tanstack-start/`) documents `@sentry/tanstackstart-react` (alpha) — do not migrate onto it unless explicitly asked. If you do, still obey BFF/cookie rules and never name files `*.client.ts` / `*.server.ts`.
- ❌ Call an API endpoint that has no contract in `@finobo/api-contracts`.
- ❌ Call `apiFetch` from a client component.
- ❌ Store auth tokens in localStorage/sessionStorage, or expose them to the browser.
- ❌ Use the layout `beforeLoad` as the only protection for a server fn.
- ❌ Skip Zod parsing in server fns that accept input.
- ❌ Use `redirect()` inside try/catch.
- ❌ Manually edit `paraglide/` or `routeTree.gen.ts`.
- ❌ Add URL-prefixed locales (`/en/...`).
- ❌ Hardcode user-facing copy in a server fn, store, or catch block.
- ❌ Write a plural by hand (`${count} lån`, a ternary on the count that picks a word) — a count gets a Paraglide message with plural variants.
- ❌ Render an amount, count or date raw, or truncate one — format it with `Intl` in the current locale (`getLocale()`) and give it the room. In a flex or grid row of user data, the text child gets `min-w-0` and a fixed-size avatar or icon gets `shrink-0`.
- ❌ Define a Zustand store inside a component.
- ❌ Duplicate a numeric/business limit that's also enforced by a Zod schema in `@finobo/api-contracts` — export it as a named constant from the contract package and import it on both sides.
- ❌ Assume Start server functions or routes can hold backend logic beyond calling the API — `apps/api` is the only place business logic, persistence, and integrations run.
- ❌ React to a user action in a `useEffect` — move the logic to the event handler.
- ❌ Commit `.env` — only `.env.example` is committed.
- ❌ Render a person's name, email, phone number or address as text without the `ph-no-capture` class on the element around it — autocapture and session replay would otherwise record its text ([`docs/posthog.md`](../../docs/posthog.md)).
- ❌ `captureEvent` an outcome the API decides (a lead, a booking, an answer it stores) or an event the API already sends — send the context on the request and let the API capture it (D199, [`docs/posthog.md`](../../docs/posthog.md#how-the-web-side-works)).

## Nested AGENTS.md

Folder-specific rules live next to the code they govern:

- [`src/routes/AGENTS.md`](src/routes/AGENTS.md) — router rules and router Intent skills.
- [`src/features/AGENTS.md`](src/features/AGENTS.md) — server function rules, worst-case UI check, multi-step composition, server-fn Intent skills.
- [`src/lib/api/AGENTS.md`](src/lib/api/AGENTS.md) — API client (`apiFetch`) rules.
- [`src/lib/auth/AGENTS.md`](src/lib/auth/AGENTS.md) — authentication and session rules.
- [`src/lib/query/AGENTS.md`](src/lib/query/AGENTS.md) — TanStack Query rules.
- [`e2e/AGENTS.md`](e2e/AGENTS.md) — Playwright journey rules and how to run, debug and add them.
