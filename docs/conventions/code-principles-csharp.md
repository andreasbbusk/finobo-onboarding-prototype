# Code principles — C#

The skill [`.agents/skills/code-principles-csharp/SKILL.md`](../../.agents/skills/code-principles-csharp/SKILL.md) is the short checklist; this page holds the reasoning and examples. It builds on the shared principles in [code-principles.md](code-principles.md) (SOLID, DRY, Clean Code, comments, YAGNI, the 30-line rule) — read those first.

`.cs` — `apps/api` (the .NET backend).

## C# and .NET reinforcements (repo-specific)

`apps/api` only. Read [`apps/api/AGENTS.md`](../../apps/api/AGENTS.md) first for the toolchain gotchas and [`apps/api/src/AGENTS.md`](../../apps/api/src/AGENTS.md#the-reference-rule) for the reference rule — this section is about how the code inside those boundaries is written.

- **`async`/`await` end-to-end.** Never `.Result` or `.Wait()` on an async path — they deadlock and burn threads. Pass `CancellationToken` through. Do **not** write `.ConfigureAwait(false)`: this host is ASP.NET Core on .NET 10 and has no `SynchronizationContext`, so the default await already continues on the thread pool. The call is noise. `ConfigureAwaitTests` fails the suite if it comes back, and `CA2007` is silenced in `.editorconfig` so an analysis-level bump cannot turn the boilerplate on again.
- **Warnings are errors.** `dotnet build FinoboPlatform.slnx` fails on a warning, so there is no such thing as "clean up the warning later". Don't reach for `#pragma warning disable` without the one-line why beside it. Four C# rules are checked rather than trusted: `OneTypePerFileTests`, `PragmaReasonTests` (a `//` reason on the line or the line above) and `RequestDtoTests` in UnitTests `Architecture/` fail the suite, and `src/BannedSymbols.txt` fails the build on `Task.Result`, `Task.Wait()` and `GetAwaiter().GetResult()`.
- **Honor nullable reference types.** Don't paper over a warning with `!` unless you can state why the value cannot be null there. `= null!` on a DTO property is a deliberate contract shape, not a shortcut — see rule 3 in `apps/api/src/FinoboPlatform.Api/AGENTS.md`.
- **Prefer `record` / `readonly record struct` for immutable data** — payloads, projections, value objects, results. Reserve `class` for things with behaviour and identity. Response DTOs are positional records and request DTOs are classes with settable properties, and that is a measured emitter constraint rather than taste: `docs/api/reference/contract-pipeline.md` has the measurements.
- **Model "one of N outcomes" as a closed type union**, not a bag of nullable fields or a bool pair. `OtpOutcomes` and `AddressProviderFailure` are the existing shape.
- **Depend on abstractions that `Core` owns.** A port interface lives in `Core`; its implementation lives in `Infrastructure`. If making code compile seems to need a `MustNotReference` relaxation, the code is in the wrong project — move it, or put the dependency behind a `Core` interface.
- **Database ports use the repository suffix.** Name a port over the database `I*Repository` and its implementation `*Repository`. The ports kept outside the rule, and why, are in `apps/api/src/AGENTS.md` (folder convention, rule 4).
- **Multi-line DI registration belongs in an `IServiceCollection` extension.** More than one `services.Add…()` for one feature gets grouped into `AddXxx(this IServiceCollection, …)` in a static class next to the feature — `AddOtpModule()`, `AddPlatformIdentity()`. The composition root reads one line per feature. Inline multi-line blocks in `Program.cs` are a refactor signal.
- **`Program.cs` composition must be shared with the tests that exercise it, not mirrored by them.** Two copies of a pipeline sequence means nothing checks that they agree; `UsePlatformPipeline()` exists because a mirrored six-call pipeline let `app.UsePlatformAuthGuards()` be deleted with the whole suite still green (D71, D73).
- **Register a single service with `TryAdd*`** (`TryAddSingleton` and friends) unless a deliberate override is the point, and comment the override then. A plain `Add*` silently replaces or duplicates another module's registration. A service resolved as a set (`IAuthorizationHandler`, `IValidateOptions<T>`) takes `TryAddEnumerable`: `TryAdd*` checks the service type only, so it drops every implementation after the first.
- **Never inspect `IServiceCollection` to decide something about another module's registrations or instances.** Take the decision's input explicitly: from configuration, or from a value the other module's registration returns.
- **Prefer `IReadOnlyList<T>` / `IReadOnlyDictionary<TK,TV>` on public surfaces**; keep mutable collection types internal.
- **`System.Console` is banned in `src/`** by a banned-API analyzer. Use `ILogger`, and read the `error-handling` skill for which failures reach Sentry.

### XML doc comments (C#)

René, 2026-09-23: *"The XML docs should as well be as short as possible. All the params should only describe the params that are not self-saying."*

What the compiler enforces: nothing. `GenerateDocumentationFile` is on (for `IDE0005`), but `CS1591` (missing doc) and `CS1573` (partial `<param>` set) are in `NoWarn` in `apps/api/Directory.Build.props`. The coverage convention and its traps (crefs keep usings alive) are in [`apps/api/AGENTS.md`](../../apps/api/src/AGENTS.md#the-doc-comment-convention-and-the-failure-each-rule-prevents).

- **`<summary>`: one short sentence.** Never a paragraph.
- **`<param>` / `<typeparam>` only where name and type don't already say it.** `CancellationToken ct`, `Guid personId`, `ILogger logger` get none.
- **`<returns>` / `<exception>` only when non-obvious** — a null or empty case, a thrown type a caller must handle.
- **No `<remarks>`, no `<para>`.** Anything longer goes to `docs/` with a one-line pointer.
- **On a published DTO, `<summary>` and a positional `<param>` become the `openapi.json` description** — consumer copy, so editing one changes the document ([published descriptions](../api/reference/published-descriptions.md)).
- **Test methods carry no XML docs** (`tests/AGENTS.md`).

```csharp
// Before
/// <summary>
/// Loads the person's loans. This replaced the old per-loan query after we
/// measured N+1 round trips on staging (2026-08-30), so it now reads all rows at once.
/// </summary>
/// <param name="personId">The ID of the person.</param>
/// <param name="ct">The cancellation token.</param>
/// <returns>The loans.</returns>
Task<IReadOnlyList<Loan>> GetLoansAsync(Guid personId, CancellationToken ct);

// After
/// <summary>The person's loans; empty when none are submitted.</summary>
Task<IReadOnlyList<Loan>> GetLoansAsync(Guid personId, CancellationToken ct);
```

```csharp
// Before
// Note: we deliberately hash first — not for speed, but for safety. The point is
// that comparing raw tokens leaks timing, which is exactly what an attacker wants.
// After
// Fixed-time compare on hashes; a raw compare leaks the token through timing.
```

```csharp
// Before
// Loop over the rows and map each one to a Loan.
return rows.Select(ToLoan).ToList();
// After
return rows.Select(ToLoan).ToList();
```

## File layout (C#): one top-level type per file

**A `.cs` file declares exactly one `public` or `internal` top-level type, and the file is named after that type.** `SendOtpRequest` lives in `SendOtpRequest.cs`. This is a hard rule, not a preference (René, 2026-08-24).

Nested types don't count — a type nested inside its parent is part of that parent, and `PatchValue<T>` declaring a method is one type. What the rule forbids is a file that is a *bag* of sibling types: `OtpRequests.cs` holding six request classes.

**Where DTOs go.** A module's wire types go in a folder per direction, one file per type:

```
Api/Modules/Otp/
  Requests/
    SendOtpRequest.cs
    VerifyOtpRequest.cs
    VerifyOtpLead.cs
    ContactInput.cs
    ContactConsentInput.cs
    Attribution.cs
  Responses/
    SendOtpResponse.cs
    VerifyOtpResponse.cs
  OtpEndpoints.cs
  OtpModuleStartup.cs
  OtpRoutes.cs
```

Moving a type between namespaces is safe for the published contract: `openapi.json` keys a component on the **type name** alone, so a pure move changes no bytes in it. Verify that rather than assume it — `dotnet build` rewrites the document, and `git diff HEAD -- openapi.json` from `apps/api` is the check.

**Why it is worth the file count.** A bag file has no single reason to change, so every reviewer of any one type reads all of them and every diff touches a file six other types share. It also hides growth: a seventh class appended to `AuthRequests.cs` looks like a small diff, where a seventh file is visible in the tree.

### The state of the tree

The rule holds solution-wide (D74): no file in `src` or `tools` declares more than one
top-level type. `tests/` keeps a handful of deliberate exceptions — the RLS matrix files and a
generic type beside its non-generic companion — recorded in the `AGENTS.md` beside each file (`tests/FinoboPlatform.IntegrationTests/Persistence/`,
`tests/FinoboPlatform.UnitTests/Support/Doubles/`).

## Pre-finalize checklist — C#

Run this before reporting a C# coding task done:

- [ ] Each method ≤ ~30 lines, or has a one-line comment explaining why not.
- [ ] **One top-level type per file, and the file is named after it.** No new bag files.
- [ ] New request/response DTOs are under `Modules/<Module>/Requests/` or `Responses/`, one per file.
- [ ] No class does two unrelated things. (Class name passes the no-"and" test.)
- [ ] No copy-pasted block longer than ~3 lines without a clear reason.
- [ ] Collaborators are injected via DI; port interfaces live in `Core`, implementations in `Infrastructure`.
- [ ] Database ports and implementations use `I*Repository` / `*Repository`, apart from the recorded pending decisions.
- [ ] Multi-line DI registration lives in an `IServiceCollection` extension, not inline in `Program.cs`.
- [ ] Pipeline composition is shared with the tests that exercise it, not mirrored.
- [ ] No `.Result` / `.Wait()`; `CancellationToken` threaded through. No `.ConfigureAwait(false)`.
- [ ] Nullable warnings addressed honestly — no `!` without a stated why.
- [ ] No `System.Console`; failures go through `ILogger` per the `error-handling` skill.
- [ ] Names read like prose. Comments explain *why*, in English. Errors are specific and never silently swallowed.
- [ ] Every `//` comment is one or two lines: no essays, history, lab notes or epigrams. Test comments only for a non-obvious why.
- [ ] XML docs: one-sentence `<summary>`; `<param>`/`<typeparam>`/`<returns>`/`<exception>` only where not self-evident; no `<remarks>`; tests bare.
- [ ] Every new name says what the thing holds or returns — no verb-names (`Held`), metaphors (`points`) or umbrella words (`data`, `holdings`).
- [ ] No member, DTO field or option without a caller in this diff, not even for the next slice; no type whose only job is one line (a hosted service just to log).
- [ ] Overlapping types merged (a nested enum, not sibling types); a helper used by one class is a private step of it; no layer that only forwards.
- [ ] A string naming something external (HubSpot property, route, header) is one constant, referenced everywhere, tests included.
- [ ] DI: `TryAdd*` for a single service unless an override is the point (commented), `TryAddEnumerable` for a set; no `IServiceCollection` scan for another module's registrations.
- [ ] Tests cover each behaviour once; test code does not outgrow production code without a reason.
- [ ] `grep` the diff's comments for `v4`, "as before", "the old backend"; rewrite each per the *why must stand on its own* rule.
- [ ] `dotnet build FinoboPlatform.slnx` (0 warnings), `dotnet test FinoboPlatform.slnx` and `dotnet format --verify-no-changes` all pass, **run from `apps/api`** — not from the repo root, where `global.json` is never found.
- [ ] `git diff HEAD -- openapi.json` (run from `apps/api`) is empty, or the rewrite is intended and committed.

If any item fails, refactor before declaring done.
