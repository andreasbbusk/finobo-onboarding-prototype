# Code principles — TypeScript

The skill [`.agents/skills/code-principles-typescript/SKILL.md`](../../.agents/skills/code-principles-typescript/SKILL.md) is the short checklist; this page holds the reasoning and examples. It builds on the shared principles in [code-principles.md](code-principles.md) (SOLID, DRY, Clean Code, comments, YAGNI, the 30-line rule) — read those first.

`.ts` / `.tsx` — `apps/web`, `packages/*`.

## DRY across packages

- Shared cross-package logic has a home: a Zod schema/contract used by web **and** mobile goes in `@finobo/api-contracts`; a shared UI primitive goes in `@finobo/ui`; a token goes in `@finobo/tokens`. Copy-pasting these across `apps/*` is the DRY violation the monorepo exists to prevent.

## Errors

- **Errors**: throw a specific `Error` (or a typed error), or return a discriminated result (`{ ok: false, error }`). Never swallow. A bare `catch {}` or `catch (e) {}` that drops the error is a bug, not error handling.

## TypeScript / React reinforcements (repo-specific)

`@finobo/config-eslint` enforces the mechanical rules below (type-only imports, floating promises, `enum`, nested components, `console.*` in `apps/web`) and warns on functions over 30 lines, so `pnpm lint` catches them before review does.

- **`strict` is on, and so are `noUncheckedIndexedAccess`, `noUnusedLocals`, `noUnusedParameters`, `noFallthroughCasesInSwitch`, `verbatimModuleSyntax`.** Don't fight them. Honor `noUncheckedIndexedAccess`: `arr[0]` is `T | undefined` — handle the `undefined`, don't `!` it away.
- **Never paper over the type system.** No `as any`, no non-null `!`, no `@ts-ignore` unless you can write the one-line *why* it's safe. Prefer `as const`, type guards, and narrowing over assertions.
- **`verbatimModuleSyntax` is on** — use `import type { … }` for type-only imports (mixing a value and a type in one `import` fails the build). Formatting is Prettier via `@finobo/config-eslint/prettier` and linting is ESLint — run `pnpm format` / `pnpm lint` rather than hand-aligning.
- **Validate at every boundary with Zod, always.** User input, server function input, env vars, external API responses. Parse, don't cast: `schema.parse(raw)`, never `raw as Shape`. TypeScript types are erased at runtime — a cast is a lie at the boundary.
- **`async`/`await` end-to-end.** No floating promises (await them or explicitly `void`).
- **Prefer `type` aliases and discriminated unions** over `enum` and class hierarchies for data shapes. Model "one of N states" as a tagged union, not a bag of optional booleans.
- **Prefer `readonly` / `ReadonlyArray<T>`** on public surfaces and props; reserve mutable types for local internals.
- **Components and hooks are units too.** Never define a component or a Zustand store inside another component (re-creates every render — repo anti-pattern). Extract derived logic into a `use*` hook when a component's body grows past the 30-line signal.
- **Security ordering is not stylistic.** In an authenticated server function, `await verifySession()` is the FIRST statement, then Zod parse, then the work. Reordering these is a vulnerability, not a refactor. Never put `redirect()` inside a `try/catch`.
- **Respect package boundaries** (root `AGENTS.md`): `@finobo/api-contracts` stays dependency-free except `zod`; no client app or shared package depends on a database driver, a storage SDK or an identity SDK.

## Pre-finalize checklist — TypeScript

Run this before reporting a TypeScript coding task done:

- [ ] Each function/component ≤ ~30 lines, or has a one-line comment explaining why not.
- [ ] No module/component does two unrelated things. (Name passes the no-"and" test.)
- [ ] No copy-pasted block longer than ~3 lines without a clear reason; shared logic lives in the right `packages/*`.
- [ ] No `as any`, no `!` non-null, no `@ts-ignore` without a one-line justification.
- [ ] `noUncheckedIndexedAccess` honored — indexed/optional access is narrowed, not forced.
- [ ] Every boundary (input, action args, env, external response) goes through `schema.parse(...)`, not a cast.
- [ ] Type-only imports use `import type`; collaborators are passed in, not reached for as singletons.
- [ ] No floating promises.
- [ ] In authenticated server functions: `verifySession()` first, Zod parse second, work third; no `redirect()` in try/catch.
- [ ] Names read like prose. No comments compensating for poor names. Comments (if any) explain *why*, in English.
- [ ] Every comment is one or two lines: no essays, history, lab notes or epigrams. Test comments only for a non-obvious why.
- [ ] Every new name says what the thing holds or returns — no verb-names (`Held`), metaphors (`points`) or umbrella words (`data`, `holdings`).
- [ ] Errors are specific and never silently swallowed (no empty `catch`).
- [ ] No member, field or option without a caller in this diff, not even for the next slice; no type whose only job is one line.
- [ ] Overlapping types merged; a helper used by one module is private to it; no layer that only forwards.
- [ ] A string naming something external is one constant, used everywhere including tests.
- [ ] Tests cover each behaviour once; test code does not outgrow production code without a reason.
- [ ] `grep` the diff's comments for `v4`, "as before", "the old backend"; rewrite each per the *why must stand on its own* rule.
- [ ] `pnpm lint` and `pnpm typecheck` pass (both run through Turbo; filter to the touched package if needed).

If any item fails, refactor before declaring done.
