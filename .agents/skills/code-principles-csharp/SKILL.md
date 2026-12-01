---
name: code-principles-csharp
description: C#-specific coding standards for `apps/api`. Use when designing, refactoring or moving C# code, and for the pre-commit check when `.cs` is staged.
---

# code-principles-csharp

## When to use

- TRIGGER when: designing or refactoring a class, service, endpoint, DTO or module in `.cs` files under `apps/api`; deciding which file a new type goes in; a refactor that moves or splits C# code; the pre-commit checklist the `git` skill §7 asks for when `.cs` is staged.
- SKIP: TypeScript (`.ts`/`.tsx` in `apps/web`, `packages/*` → `code-principles-typescript`); edits inside an existing method that add no new unit, one-line fixes, prose/config/generated files (.NET `obj/`, `bin/`, `Migrations/`, `Persistence/Entities/`).

Run the list before reporting done. Any function over ~30 lines is a refactor candidate; if it stays long, say why in one line.

## C#

Run [Code principles](../../../AGENTS.md#code-principles) in the root `AGENTS.md` too; this list adds only what is specific to the language.

- `dotnet test` (UnitTests `Architecture/`) checks one top-level type per file, a why on `#pragma warning disable`, public request DTOs and no `ConfigureAwait`.
- File named after its type; DTOs in `Modules/<Module>/Requests|Responses/`.
- Thread `CancellationToken`; no `!` without a stated why; log with `ILogger`.
- Records for immutable data; closed type unions for "one of N outcomes"; `IReadOnlyList`/`IReadOnlyDictionary` on public surfaces.
- Ports live in `Core`, implementations in `Infrastructure`; database ports are `I*Repository`/`*Repository`.
- DI: collaborators injected; multi-line registration in an `IServiceCollection` extension; `TryAdd*` for a single service, `TryAddEnumerable` for a set; never scan `IServiceCollection` for another module.
- Pipeline composition is shared with tests, not mirrored.
- Every retry is built with Polly (`AddResilienceHandler` for an `HttpClient`, else a `ResiliencePipeline` on the class's `TimeProvider`), never a hand-rolled loop with `Task.Delay`; exceptions and telemetry rules in [`apps/api/AGENTS.md`](../../../apps/api/AGENTS.md#retries).
- XML docs: one-sentence `<summary>`; `<param>`/`<returns>`/`<exception>` only if not self-evident; no `<remarks>`; tests bare.
- From `apps/api`: `dotnet build FinoboPlatform.slnx` (0 warnings), `dotnet test`, `dotnet format --verify-no-changes`; `git diff HEAD -- openapi.json` empty or intended.

Reasons and examples: [`docs/conventions/code-principles-csharp.md`](../../../docs/conventions/code-principles-csharp.md), and the shared principles in [`docs/conventions/code-principles.md`](../../../docs/conventions/code-principles.md).
