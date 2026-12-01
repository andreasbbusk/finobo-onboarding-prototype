---
name: code-principles-typescript
description: TypeScript-specific coding standards for `apps/web` and `packages/*`. Use when designing, refactoring or moving TS code, and for the pre-commit check when `.ts`/`.tsx` is staged.
---

# code-principles-typescript

## When to use

- TRIGGER when: designing or refactoring a module, hook, server function, store or component in `.ts`/`.tsx` files in `apps/web` or `packages/*`; deciding which file a new type goes in; a refactor that moves or splits TypeScript code; the pre-commit checklist the `git` skill §7 asks for when `.ts`/`.tsx` is staged.
- SKIP: C# (`.cs` under `apps/api` → `code-principles-csharp`); edits inside an existing function that add no new unit, one-line fixes, prose/config/generated files (`paraglide/`, `*.gen.ts`, `packages/api-contracts/generated/`).

Run the list before reporting done. Any function over ~30 lines is a refactor candidate; if it stays long, say why in one line.

## TypeScript

Run [Code principles](../../../AGENTS.md#code-principles) in the root `AGENTS.md` too; this list adds only what is specific to the language.

- No non-null `!` without a one-line why.
- Trust boundaries are validated with Zod `parse`, never a cast.
- Prefer `type` + discriminated unions; `readonly` on public surfaces.
- Never define a store inside a component; extract logic into `use*` hooks.
- Collaborators are passed in, not module singletons.
- Authenticated server functions: `verifySession()` first, Zod parse second, work third; no `redirect()` in try/catch. Pre-auth onboarding server functions do not call `verifySession()` (the API authorizes them from the forwarded proof cookies).
- Shared logic goes to `@finobo/api-contracts`, `@finobo/ui` or `@finobo/tokens`.
- Errors are specific and never swallowed.
- `pnpm lint` and `pnpm typecheck` pass.

Reasons and examples: [`docs/conventions/code-principles-typescript.md`](../../../docs/conventions/code-principles-typescript.md), and the shared principles in [`docs/conventions/code-principles.md`](../../../docs/conventions/code-principles.md).
