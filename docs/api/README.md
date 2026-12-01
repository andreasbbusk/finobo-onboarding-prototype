# apps/api docs

Three kinds of document, and the difference is what you want from it.

| | |
| --- | --- |
| [`shared/`](shared/README.md) | **One page per pipeline feature.** Trigger to mechanism to result, one diagram, then that feature's measurements, traps and decisions |
| [`modules/`](modules/) | **One page per module.** [Address](modules/address.md), [OTP](modules/otp.md), [onboarding](modules/onboarding.md), [meetings](modules/meetings.md) and the [calculator](modules/calculators.md) with its [engine](modules/calculator-engine.md). |
| [`reference/`](reference/) | **The areas that belong to no single feature or module** — the contract pipeline, the data layer, and what belongs to the request pipeline as a whole |

## One subject, one document

A subject's shape and its detail live in the **same** file. The alternative was
tried and removed: the seven cross-cutting subjects each had a short page here *and*
a long section in one 395-line reference, so the same fact had two homes — and each
time one was corrected the other went stale.

Where a document outgrows **200-300 lines** it splits by *subject*, never into a
shallow half and a deep half. What that produced:

| Area | Documents |
| ---- | --------- |
| Contract | [the pipeline](reference/contract-pipeline.md) (producing and gating `openapi.json`) · [schema emission](reference/schema-emission.md) (what a C# declaration publishes) · [published descriptions](reference/published-descriptions.md) (which doc comments reach it) · [contract enforcement](reference/contract-enforcement.md) (architecture rule 6, both halves) |
| Data | [the data layer](reference/data-layer.md) (connection, startup assertions, re-scaffolding) · [the RLS scope](reference/rls-scope.md) · [the Postgres functions](reference/postgres-functions.md) (the `SECURITY DEFINER` set and the grant matrix) · [the integration harness](reference/integration-harness.md) · [the schema runner](reference/schema-migrations.md) |
| Cross-cutting | a feature page each in [`shared/`](shared/README.md) · [what belongs to none of them](reference/cross-cutting.md) |
| External provider | [RaadtilBolig](reference/raadtilbolig.md) (the property-data provider: seeded and live provider behavior, response mapping and rates) |
| Toolchain | [the .NET toolchain](reference/toolchain.md) (the build, test and configuration traps behind the rules in `apps/api/AGENTS.md`) |
| Source layout | [the source layout](reference/source-layout.md) (why the folder convention, the doc-comment convention and the reference rule in `apps/api/src/AGENTS.md` hold) |

The binding rules sit beside the code they govern: the reference rule in
[`apps/api/src/AGENTS.md`](../../apps/api/src/AGENTS.md#the-reference-rule), where module code goes
in [`Modules/AGENTS.md`](../../apps/api/src/FinoboPlatform.Api/Modules/AGENTS.md#where-module-code-goes),
and the toolchain traps in [`apps/api/AGENTS.md`](../../apps/api/AGENTS.md). These documents carry
the reasoning they point at.
