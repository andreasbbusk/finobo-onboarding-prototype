# Verify by experiment

The `verify-by-experiment` skill is the short checklist; this page holds the method and the worked defects.

A green test proves the code passes the test. It does not prove the test would
notice if the behaviour disappeared. Those are different claims, and only the
second one is worth anything.

So: **break the behaviour, re-run, and confirm the right test fails.** A test that
still passes with the behaviour reverted is worse than no test, because it is
believed.

This is cheap. It is a one-line edit, one build and one test run — a few minutes
against a defect that otherwise ships behind a green suite.

## The loop

1. Name the exact claim. "Auth runs before validation", not "auth works".
2. Break precisely that, and nothing else.
3. Re-run the suite.
4. Check that the **right** test failed — ideally only that one. A mutation that
   fails twenty tests has told you the suite is coupled, not that your claim holds.
5. Restore, and confirm you are back to the baseline count.
6. Report which mutation you applied and the exact counts.

If nothing fails, you have found a hole. That is a success of the method, not a
failure of it: you now know something you believed was unpinned.

## Designing the experiment

**One variable.** Two changes in one command give a result you cannot attribute.
This has already produced a wrong cause written into a project ledger and reported
to a human: a failure was reproduced with a deleted cache *and* an unset
environment variable at once, and the cache was blamed. It was the variable.

**Validate the instrument.** Before trusting "zero calls were made", show the same
counter reporting a call it should see. The measurement that found a live sign-out
defect was believed because it came with two controls: the same client issued one
call for a different operation, and issued the missing call once a session was
placed in the store. Without those, "zero" only means the counter might be broken.

**Pair every claim of absence with a presence.** "No error reported", "no field
logged", "no row visible" are all satisfied by a broken test. Assert the same
thing *present* through the same code path in a sibling case — every
401-before-400 guard case is paired with the same request carrying a valid token,
which proves the 400 was reachable.

**State the sample.** This is the single most common way a correct measurement
becomes a wrong conclusion here. Every one of these was a real measurement and a
false generalisation:

| Reported | True only |
|---|---|
| "`dotnet test` is broken" | from the repo root |
| "`strict.response` changes nothing" | while every response was a `$ref` |
| "`format` is never asserted" | for shapes the emitter did not hoist |
| "a second class breaks build reproducibility" | for the one project not using the sorting generator |

Before generalising from a result — yours or an agent's — ask what it was measured
on and whether anything else is in that class.

## What counts as evidence

**An assertion is only evidence when its subject is the mechanism under test.**
The canonical version here: a `42501` permission-denied assertion proves nothing
about the mechanism that was supposed to refuse the query, because plenty of other
things also refuse it. Several tests have passed for exactly this wrong reason.
Ask what else would satisfy the assertion.

Watch for the difference between a **hard refusal and a silent filter** — they are
not the same evidence. Under row-level security a wrong role errors; a wrong
predicate quietly returns nothing. A test asserting "no rows" cannot tell them
apart, so assert the error when the error is the point.

**A guard over an empty set passes.** `Assert.All` over zero endpoints is green and
tells you nothing. Pair it with `Assert.NotEmpty`. Several checks in this repo could
not be written at all until an endpoint existed, and faking them would have been
worse than deferring them.

**Never pipe a command whose exit status you trust into `tee`**: without `pipefail`
the pipeline reports `tee`'s status, so a failed run reads as green.

**Prove reachability before calling code dead.** A `catch` clause nothing exercises
might be unreachable or might be a hole. Write a probe that reaches it. A
cancellation clause in this repo turned out to be live, untested, and — once tested —
wrong in a way that broke a documented fail-closed guarantee.

## Confirming your mutation actually compiled in

A surprising result is usually a stale build. Check before you believe it.

**In .NET, use the build log, not a file hash.** `dotnet build -v n` prints
`Skipping target "CoreCompile" because all output files are up-to-date` when nothing
recompiled, and omits it when the compiler ran. That is the reliable signal.

Two recipes that look reliable and are not:

- **`strings -el` on the assembly cannot see C# attribute arguments.** A literal like
  `[JsonPropertyName("error_code")]` lives in the UTF-8 `#Blob` heap, not the UTF-16
  `#US` heap, so grepping for it finds nothing whether or not your change compiled.
  `strings -a` finds it.
- **`md5sum` on the DLL gives false positives.** Measured on this repo: one project
  produced two different hashes across 30 rebuilds of *unchanged* source, split
  roughly evenly, differing only in identity fields — MVID, PDB GUID and two
  content-derived timestamps — with byte-identical IL. The cause was a source
  generator that does not guarantee the order it emits classes in. So a hash that
  changed does **not** prove your edit compiled in. A hash that stayed equal still
  proves nothing recompiled, so the negative direction survives.

**A mutation the compiler rejects is a result, not an obstacle.** If deleting a call
trips an unused-member or unused-using diagnostic under warnings-as-errors, the
analyzer is doing real work. Re-express the mutation as a behaviour change that keeps
the member referenced, and record that the compiler caught the crude version.

**A warm build can hide a broken one.** Where the build has a cache or a generated
artifact, a green local run may have skipped the step that fails in CI. Delete the
artifact and the intermediate output and try again before concluding it works. In
this repo `dotnet build` boots the application to emit its OpenAPI document, so a
throw during host construction is a *build* failure — and one that only appears cold.

**Check the environment before the code.** When a local gate is green and CI is red,
suspect the environment first. A variable exported empty locally is a common cause,
and emptiness is sometimes itself a meaningful value — this repo's devcontainer
exports an empty Sentry DSN, which is Sentry's own disable value, so a
DSN-dependent failure cannot reproduce locally without unsetting it properly.

## Reporting the result

Give the mutation, the failures and the counts — not an adjective.

> Mutation: dropped `0` from the outage set in the classifier.
> Result: 153 → 152 passed, 1 failed, `Throws_a_paged_502_bad_gateway_on_an_outage(status: 0)`.
> Restored; count back to 153.

Say what you did **not** test. An admitted hole beats a confident guess. And if an
experiment contradicts the finding that prompted it, report that — a proposed
finding withdrawn by the experiment meant to confirm it is the method working.

## Checklist

Run before claiming a behaviour is covered, or reporting a finding:

- [ ] Every behaviour claimed as covered was broken, and the right test failed.
- [ ] Counts reported, before and after, and the baseline restored.
- [ ] One variable per experiment.
- [ ] Any claim of absence is paired with the same thing present through the same path.
- [ ] Any assertion used as evidence has the mechanism under test as its subject.
- [ ] Any `All`-style guard is paired with a non-empty assertion.
- [ ] The mutation is confirmed to have compiled in, by the build log rather than a hash.
- [ ] Cold-build and environment checked if the result was surprising or CI disagrees.
- [ ] The sample is stated for any measurement being generalised.

If an item fails, fix it before declaring done.
