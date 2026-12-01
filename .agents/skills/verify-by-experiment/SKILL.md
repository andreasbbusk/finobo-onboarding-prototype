---
name: verify-by-experiment
description: Prove a claim by breaking what it depends on and watching what fails. Use when claiming a test covers something, something is absent or unused, or why something failed.
---

# verify-by-experiment

## When to use

- TRIGGER when: claiming a test covers a behaviour; asserting something is absent or dead (no error reported, no field logged, no header trusted, no row visible, code unused); explaining why something failed.
- SKIP: formatting, generated files, and claims true by construction that are cheaper to read than to break (a constant's value, a `using` you just added). If you catch yourself skipping because the experiment is inconvenient, that is the case that needs it.

A green test proves the code passes, not that the test would notice the behaviour disappearing.

1. Name the exact claim ("auth runs before validation", not "auth works").
2. Break precisely that, one variable at a time.
3. Re-run; check the right test failed, ideally only that one. If nothing fails, you found a hole.
4. Pair every claim of absence with the same thing present through the same path; guard `All`-style checks with a non-empty assertion.
5. Confirm the change compiled in by the build log, not a file hash.
6. If the result is surprising or CI disagrees, try a cold build and check the environment first.
7. Restore, confirm the baseline count, and report the mutation, the counts, the sample measured and what you did not test.

Method and worked defects: [docs/conventions/verify-by-experiment.md](../../../docs/conventions/verify-by-experiment.md)
