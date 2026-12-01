---
name: testing
description: Where test files go and how they are named. Use when creating, moving or renaming a test file, or adding an endpoint, server fn or auth gate that needs a test.
---

# testing — test placement (Finobo monorepo)

## When to use

- Apply the pre-finalize checklist before reporting any task that adds or moves a test.
- TRIGGER when: creating a new test file (`*.test.ts`, `*.test.tsx`, `*Tests.cs`, `apps/web/e2e/**/*.spec.ts` journeys); deciding where a test file belongs; moving or renaming tests; adding an endpoint to `apps/api` (it needs a contract test); adding a server fn or auth/onboarding gate in `apps/web`; reviewing a diff that adds test files.
- SKIP: changes to the body of an existing test that don't move or add a file; test *content* quality, which the `code-principles-csharp` and `code-principles-typescript` skills own (the 30-line rule applies to specs too).

This skill answers one question well: **where does this test file go?** It complements
`code-principles-csharp` and `code-principles-typescript` (which govern how the test is written) and the architecture rules in
`AGENTS.md` (which govern where source goes).

**Match the convention already in force where you are editing.** There is no monorepo-wide
rule, and imposing one is not the job of a task that happens to add a test.

> **History, so you don't reinstate a dead rule.** This skill used to encode one rule for
> `apps/api-fastify`: every spec in a `tests/` folder beside the code it covered, no
> colocated exceptions. PLAT-330 deleted that app, and measured after the deletion, that
> rule governs **zero** backend files — `packages/api-contracts` colocates and
> `packages/ui` uses component folders, so applying it there would contradict both. If
> you find prose telling you to put a **backend** spec in a `tests/` folder, it is
> talking about an app that no longer exists. `apps/web` later chose sibling `tests/`
> for its Vitest specs; that is a web convention, not a revival of the Fastify rule.

## `apps/api` — three test projects, each mirroring `src/`

The .NET solution splits by what a test needs, not by what it covers:

| Project                            | For                                                     |
| ---------------------------------- | ------------------------------------------------------- |
| `FinoboPlatform.UnitTests`         | pure logic, no host and no container                    |
| `FinoboPlatform.IntegrationTests`  | a real Postgres container, in Testcontainers            |
| `FinoboPlatform.ContractTests`     | a host in memory: endpoints, guards, the OpenAPI document |

Which project a new test belongs in is a question about its dependencies: needing a
database makes it an integration test even if it reads like a unit test.

**Inside a project, a test sits in the folder mirroring the `src/` folder that owns its
subject.** `Core/Modules/Otp/` is tested from `Modules/Otp/`; `Api/Auth/` (its `Schemes/`
and `Requirements/`) from `Auth/`. A test whose subject is the solution's own shape — the
layering, the pipeline composition, the host booting at all — goes in `Architecture/`.
`apps/api/AGENTS.md` has the layout.

Files are named `<Subject>Tests.cs` (`OtpServiceTests.cs`, `AddressEndpointTests.cs`),
one top-level type per file. **The four RLS matrix files in IntegrationTests are the
deliberate exception**: `Persistence/PolicyMatrix.cs`, `Persistence/PolicylessTables.cs`,
`Persistence/PersonColumnGrants.cs` and `Persistence/Rpc/RpcGrantMatrix.cs` each keep
two to four `internal delegate`s beside the matrix class, because those delegates are the
matrix's column signatures and mean nothing apart from the table they type. Splitting
them makes the code worse — don't.

A census counting top-level declarations finds a fifth,
`UnitTests/Support/Doubles/RecordingLogger.cs`, which declares `RecordingLogger` and
`RecordingLogger<T>`. **Generic-arity siblings count as one type** and that file is
correct as it stands.

**Shared fixture code goes in a subfolder, never beside the tests that use it:**
`Support/` in UnitTests *and* ContractTests, `Harness/` in IntegrationTests. Both
`Support/` folders subdivide **by what a fixture is, not by feature** — `Hosts/` and
`Doubles/` in each, plus `Probes/` in ContractTests. That is deliberate: the fixture
graph is a web (one host builds on another; one double serves several features), so a
feature partition would turn each shared fixture into an import from one feature folder
into another, which is precisely the coupling a feature folder exists to deny. Grouping
by kind never depends on how many consumers a fixture has.

**`Harness/` may not be renamed or moved.** `.github/workflows/mirror-test-images.yml`
hardcodes `Harness/HarnessImages.cs` in a `paths:` trigger, which would not error on a
rename — it would just stop firing, and a later image-tag bump would silently stop
mirroring.

A new endpoint needs a contract test. `apps/api/AGENTS.md` has the layout and the
per-project settings; `apps/api/src/AGENTS.md` has the folder convention with the reason behind each rule.

## `packages/api-contracts` — colocated

The spec sits beside its source, same name: `shared/phone.ts` →
`shared/phone.test.ts`. Scripts and overlays follow the same shape
(`scripts/emit-route-constants.test.ts`).

## `packages/ui` — one folder per component

```
packages/ui/src/components/Button/
  Button.tsx
  Button.test.tsx
  index.ts
```

The component folder _is_ the unit, so the spec has an unambiguous sibling. Do not
"standardize" these. Per `packages/ui/AGENTS.md`, every component has a Vitest test.

## `apps/web` — Vitest and Playwright journeys

`apps/web` has two kinds of test. The rules and the reasons are in the Testing section of
[`apps/web/AGENTS.md`](../../../apps/web/AGENTS.md#testing), and the journey rules in
[`apps/web/e2e/AGENTS.md`](../../../apps/web/e2e/AGENTS.md).

| Kind | Where | Runs |
| ---- | ----- | ---- |
| Integration and unit | `src/**/tests/` beside the source (Vitest + Node, mocked API) | `pnpm test` |
| Journey | `e2e/<suite>/*.spec.ts` (Playwright, real web build, real API, fresh Postgres) | `pnpm --filter @finobo/web test:e2e` |

Do **not** re-test backend business rules or `@finobo/ui` primitives. Do **not** add Testing
Library in web unless the unit is feature UI-state that is not a shared primitive. Do **not**
call `createServerFn` from Vitest; test the plain functions the handler delegates to.

Placement:

- `lib/auth/verify-session.ts` → `lib/auth/tests/verify-session.test.ts`
- Shared Vitest harness (`setup.ts`, redirect helpers, Start stubs) → `apps/web/src/test/`
  (Vitest `include` does not pick this folder up as specs)
- A journey goes in `apps/web/e2e/<suite>/`, the folder of its feature (`e2e/onboarding/`,
  `e2e/dashboard/`).

When a new authenticated server fn or route guard lands, add or extend an
integration spec for the gate it relies on (`verifySession`, phone-proof,
`redirectIfAuthenticated`) if that path is not already covered.

## Pre-finalize checklist

Before reporting a task that adds or moves a test:

- [ ] The new test follows the convention **already in force in that workspace**, not a
      rule carried over from another one.
- [ ] A new `apps/api` test is in the project its dependencies dictate — a database or a
      real provider means IntegrationTests, whatever the test reads like.
- [ ] Inside that project it is in the folder mirroring the `src/` folder that owns its
      subject (or `Architecture/`), and any shared fixture went to `Support/`/`Harness/`
      rather than beside it. Not at the project root — none of the three is flat.
- [ ] A new endpoint in `apps/api` gained a contract test, and the `.bru` request that
      goes with it (see the `api-bruno-sync` skill).
- [ ] `packages/ui` specs were left inside their component folders; `api-contracts` specs
      beside their sources.
- [ ] New `apps/web` Vitest specs sit in a sibling `tests/` folder; harness-only files stay in
      `src/test/`. They mock the API. Only a journey in `e2e/` boots `apps/api`.
- [ ] A new web auth/onboarding gate has an integration spec if that redirect/cookie
      path was not already covered.
- [ ] Moved files had their relative imports re-pointed — including inside `vi.mock()`
      path strings and dynamic `await import()` calls, which `tsc` does **not** check.
      `pnpm test` catches those.
- [ ] `pnpm test` passes from the repo root, and `dotnet test FinoboPlatform.slnx` from
      `apps/api` if the change touched the solution.
