# AGENTS.md — apps/api/tests

Local rules for the three test projects (`FinoboPlatform.UnitTests`,
`FinoboPlatform.IntegrationTests`, `FinoboPlatform.ContractTests`). Everything in
[`apps/api/AGENTS.md`](../AGENTS.md) still holds (the commands, warnings-as-errors), and so does
the reference rule in [`apps/api/src/AGENTS.md`](../src/AGENTS.md#the-reference-rule). This file covers the one place tests are deliberately **stricter** than
`src/`, and the inline comments a tidy-up must not delete. The facts the harness comments hold are in
[`IntegrationTests/Harness/AGENTS.md`](FinoboPlatform.IntegrationTests/Harness/AGENTS.md).

## No XML doc comment on a test method — ever

`CA1707` is off here and only here: `tests/Directory.Build.props` adds it to `NoWarn`, so
`Method_states_the_expectation` is legal, and the method name already **is** the documentation.
A `<summary>` above it writes the same sentence a second time, in a place the test runner never
shows.

Every test method across the three projects is bare. That is the target state. It is not a gap,
not an oversight, and not work left for you.

**The failure this prevents:** an agent reads "every public and internal member carries a doc
comment" in `apps/api/src/AGENTS.md`, finds a directory full of undocumented test methods, and
helpfully documents them. Re-documenting a single test method is the whole mistake; the only
difference is scale.

Check it rather than trusting it. From this directory:

```bash
# test methods in the three projects
grep -rhE '^\s*\[(Fact|Theory)' --include='*.cs' --exclude-dir=bin --exclude-dir=obj . | wc -l
# how many carry a doc comment on the line above: 0
grep -rh -B1 -E '^\s*\[(Fact|Theory)' --include='*.cs' --exclude-dir=bin --exclude-dir=obj . \
  | grep -c '///'
```

## Harness and support types follow the `src/` rule

`IntegrationTests/Harness/`, and `Support/` with its `Hosts/`, `Doubles/` and `Probes/`, are
ordinary internal API and carry ordinary doc comments: one short sentence per member, the fact in the
tag that owns it, no `<remarks>` and no `<para>`. The convention is written once. Read it at
[the doc-comment convention](../src/AGENTS.md#the-doc-comment-convention-and-the-failure-each-rule-prevents),
not in a paraphrase here.

**The failure this prevents:** the rule above read as "tests need no docs". A `[Fact]` has an
expectation-shaped name to lean on. `WithoutSelectAsync` and `Qualify` do not, and a caller who
guesses wrong at a harness seam gets a green test that proves nothing.

## The inline `//` comments beside assertions are load-bearing

Where a test method's name cannot carry a fact, a short inline `//` comment on the line it
protects does. These comments are *why*-only per `code-principles-csharp`, they sit beside the
assertion they explain, and they are not candidates for deletion.

**The failure this prevents:** "no useless comments" applied to a comment that is the only record
of why an assertion pins *that* exact value — a byte count, an unreachable branch, a number the
test freezes as it is rather than as it should be.
