# apps/api docs

Three kinds of document, and the difference is what you want from it.

| | |
| --- | --- |
| [`shared/`](shared/README.md) | **One page per pipeline feature.** Trigger to mechanism to result, one diagram, then that feature's measurements, traps and decisions |
| [`modules/`](modules/) | **One page per module.** What its endpoints answer and what is peculiar about it — [`address`](modules/address.md), [`auth`](modules/auth.md) ([registration](modules/auth-registration.md), [password change](modules/auth-password-change.md), [password reset](modules/auth-password-reset.md)), [`calculators`](modules/calculators.md) ([the engine](modules/calculator-engine.md)), [`dashboard`](modules/dashboard.md), [`household`](modules/household.md), [`loans`](modules/loans.md), [`meetings`](modules/meetings.md), [`onboarding`](modules/onboarding.md), [`person`](modules/person.md), [`otp`](modules/otp.md) |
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
| Cross-cutting | a feature page each in [`shared/`](shared/README.md) (incl. the [HubSpot transport](shared/hubspot.md) and the [HubSpot upload](shared/hubspot-upload.md)) · [what belongs to none of them](reference/cross-cutting.md) |
| Entra mail router | [the router and its checks](shared/email.md#the-entra-mail-router) · [the one-time-code callout](reference/entra-otp-send-callout.md) (what Entra sends, captured on dev) |
| Deployment | [the container image](reference/container-image.md) (what it is built from, why the runtime base carries ICU, how a tag becomes a revision) |
| External provider | [RaadtilBolig](reference/raadtilbolig.md) (the property-data provider: the endpoints the API calls, the fields it relies on, the rates switch per environment and its fallback) |
| Toolchain | [the .NET toolchain](reference/toolchain.md) (the build, test and configuration traps behind the rules in `apps/api/AGENTS.md`) |
| Source layout | [the source layout](reference/source-layout.md) (why the folder convention, the doc-comment convention and the reference rule in `apps/api/src/AGENTS.md` hold) |

The binding rules sit beside the code they govern: the reference rule in
[`apps/api/src/AGENTS.md`](../../apps/api/src/AGENTS.md#the-reference-rule), where module code goes
in [`Modules/AGENTS.md`](../../apps/api/src/FinoboPlatform.Api/Modules/AGENTS.md#where-module-code-goes),
and the toolchain traps in [`apps/api/AGENTS.md`](../../apps/api/AGENTS.md). These documents carry
the reasoning they point at.
