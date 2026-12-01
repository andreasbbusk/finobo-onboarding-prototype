# Code principles

Run through this every time you author or modify source in this repo. This complements the architecture rules in the root `AGENTS.md`, `apps/web/AGENTS.md` and `apps/api/AGENTS.md` — those define *where code goes*; this defines *how it's written*.

**Two languages, two skills.** This page holds the principles both share. The reinforcements, the file-layout rule and the checklist are per-language; each language has its own skill (the short checklist) and page (the reasoning and examples):

| You are editing | Skill | Page |
| --------------- | ----- | ---- |
| `.ts` / `.tsx` — `apps/web`, `packages/*` | [`code-principles-typescript`](../../.agents/skills/code-principles-typescript/SKILL.md) | [TypeScript](code-principles-typescript.md) |
| `.cs` — `apps/api` (the .NET backend) | [`code-principles-csharp`](../../.agents/skills/code-principles-csharp/SKILL.md) | [C#](code-principles-csharp.md) |

## SOLID, restated short

- **SRP** — one reason to change per module/component/hook. If the name needs the word "and", split it. A component that both fetches data and renders a complex form is two things.
- **OCP** — extend behavior by adding new cases, not by editing closed code paths. A new variant? A new entry in a lookup map or a new component, not another `if` branch bolted onto a growing chain.
- **LSP** — implementations must honor their contract. No surprise `throw` or silent no-op in a function that callers expect to return a value. A `QueryFn` that sometimes returns `undefined` instead of the data shape breaks every consumer.
- **ISP** — prefer narrow prop/param types over one fat options bag. A component taking 12 props it uses 3 of is a smell. Split the component or the type.
- **DIP** — depend on abstractions, injected as arguments. Don't reach for module-level singletons inside business logic; pass collaborators in (the API client, the query client) so the unit is testable and the dependency is visible.

## DRY

- Similar lines are fine. A block that must change together with another copy (a fix to one is needed in the other) is shared at its second copy, in the same change. Copies that wait for a third drift apart: a fix lands in one and not the others.
- Don't abstract on looks alone: code that only resembles other code, with no reason to change together, stays apart. A shared helper with five boolean flags is worse than the duplication it replaced.

## Clean Code essentials

- **Names** are intent-revealing. No abbreviations the reader has to decode. `customer` not `c`, `signatureHeader` not `sh`. Booleans read as predicates: `isLoading`, `hasAccess`, `canEdit`.
- **Shell names follow the same rule.** Variables in `.sh` scripts and in Markdown shell blocks an operator copies and runs are named for what they hold, never a single letter or an abbreviation the reader has to decode; the case follows the file or block around them. Rejected in review (René, 2026-10-22): `w` → `workDir`, `g` → `graphUrl`, `u` → `throwawayUserId`.
- **Named for what it holds, not for the verb that produced it.** A variable, parameter or property takes the noun for its contents: `loans`, `valuations`, `personId`. Never the verb behind it (`held`, `reached`, `found`, `served`), a metaphor (`points`), or a grammatical role (`result`, `data`, `items`, `value`) where a more specific noun exists. A method that converts one shape into another is named for its output — `ToLoan`, `ToInput` — not for an image of the operation (`Held`, `Summarised`). A type is named for what it contains, not for an umbrella word: a record carrying goals and valuations is not "holdings". Four names rejected in review, and what replaced them (René, 2026-09-08 and 2026-09-09): `held` → `loans` (a list of loans, twice, in two files), `points` → `valuations`, `Held(row)` → `ToLoan(row)`, `DashboardHoldings` → `DashboardGoalsAndValuations`.
- **Functions do one thing**, at one level of abstraction. Mixing "parse the input" and "persist the result" in one function is a smell — and in a server function, the canonical order is itself the separation: guard → validate → do the work.
- **Comments**: why only, as brief as possible — the full rule is [Comments: why only, one or two lines](#comments-why-only-one-or-two-lines) below. (All comments in **English** — repo rule.)
- **The *why* must stand on its own.** A comment may not use another codebase, a previous implementation, a migration, or "how it used to work" as its reason. `// fatal here, as it is in the old backend` explains nothing to the person reading it: they cannot see the old backend, and once it is deleted the sentence is unfalsifiable as well as useless. Write the reason the behaviour is correct *now* — what breaks if it is changed, which invariant it protects, which failure it was chosen over.

  This is not a style preference; it is what makes documentation survive.

  **Provenance is admissible in exactly one case**: a fixture deliberately frozen so two implementations can be proven to agree — cross-runtime test vectors, a golden file. Even then the comment says *why it is frozen*, not where it was copied from.

  **When there is no reason beyond "the previous version did it", say so plainly** rather than inventing one. `// no independent justification recorded; behaviour inherited` is honest and flags something worth deciding. A confidently invented rationale is worse than an admitted gap, because it stops the next reader looking.

## Comments: why only, one or two lines

René, 2026-09-23: *"Comments should only explain the why, as brief as possible, no essays."* Applies to every file type — TypeScript, C#, Bicep, YAML workflows, shell scripts.

- **Why only.** A non-obvious invariant, a workaround for a named bug, a security-critical ordering, surprising external behaviour. Never what or how — if a name needs a comment, rename it.
- **One or two lines.** No multi-paragraph blocks, no narrative, no history or provenance, no "measured on …" lab notes.
- **Plain statements.** No epigrams or mannered phrasing: no "not X — Y" contrasts, no aphorisms, no "the point is".
- **Evidence and design reasoning go in the commit/PR message or `docs/`**, never in code.
- **Tests:** the test name says it. Comment only a non-obvious why.
- **C# XML docs** (see [the C# page](code-principles-csharp.md#xml-doc-comments-c)): one short sentence per tag, no `<remarks>`.

## Build for now (YAGNI)

Simplicity over complexity.

- **No member without a caller.** An interface method, DTO field, option or parameter exists because a call site uses it. No type whose only job is a single line (a hosted service just to write one log line).
- **Models grow with their callers.** A model, DTO, schema, entity, table or contract has only the fields its current callers read or write. The change that adds a caller adds the fields it needs, so a model starts small and widens PR by PR.
- **Overlapping types become one.** Three sibling decision types are one type with a nested enum.
- **A helper used by one class is a private step of that class**, not a type of its own.
- **Every layer earns its place.** A layer that only forwards to the next, or exists for one stand-in, is deleted.
- **DRY for names.** A string that names something external (a property name, route or header) is a constant in one place, and every use references it, tests included. No literal where a constant exists.
- **Tests match the behaviour.** Cover what can break, once. Test code outgrowing production code is a smell to justify, not a goal.

## The 30-line rule (hard signal)

**Any function/component longer than ~30 lines is a code smell.** Before finalizing:

1. Ask: can this be split into named helpers/sub-components that each do one thing?
2. If yes, do it. The new names usually reveal intent better than comments would have.
3. If genuinely no — e.g. a flat `switch` over a union where each arm is a one-liner — leave a one-line comment explaining why it stays long.

This is a guideline, not a hard ceiling. 32 lines is fine. 60 is not. A React component whose JSX is long but whose *logic* is one thing can stay — but extract the logic (handlers, derived state) into hooks/helpers above the `return`.

**Test code counts too.** Vitest/Testing-Library specs follow the same rule. The one exception: a `it.each`/table-driven test whose body is a single Arrange-Act-Assert per row is fine even if the row count pushes line count up — the *logic* is one thing.

## Pre-finalize checklist — shell

Run this before reporting a shell task done:

- [ ] In `.sh` files and runnable Markdown shell blocks, every variable is named for what it holds — no single letters or decodable abbreviations.
