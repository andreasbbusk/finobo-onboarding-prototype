# AGENTS.md — apps/api/src/FinoboPlatform.Calculator

The calculation engine: its folder layout and why it may reference `System.*` only.
How the engine calculates: [`docs/api/modules/calculator-engine.md`](../../../../docs/api/modules/calculator-engine.md).

## Layout

```
FinoboPlatform.Calculator/      the calculation engine: pure arithmetic over System.* only (D183)
  Arithmetic/                   rounding, powers, the two payments, the curve, the weighted mean
  Refinancing/                  the refinancing calculator: inputs, steps, builder, product, summary
  Salary/                       the net of a gross monthly salary under Danish salary tax
  BannedSymbols.Calculator.txt  the common clock, randomness, environment and I/O APIs, banned here
```

## The reference rule

`Calculator` goes further than [the reference rule](../AGENTS.md#the-reference-rule), so a calculation stays a function of its inputs (D183):
`System.*` only, and no clock, randomness, environment or I/O. Enforced by `MustNotReference`,
`LayeringTests` and `BannedSymbols.Calculator.txt`. The engine uses `decimal` only, never `double` or
`float`: a written rule that review holds, with no ban or test (René, 2026-10-05). The one
exception is `Annuity.YearsToRepay`, which works out a term, not money, in `double` (C34).
