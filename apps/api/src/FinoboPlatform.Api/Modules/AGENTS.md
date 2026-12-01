# AGENTS.md — apps/api/src/FinoboPlatform.Api/Modules

Where module code goes, and the sixth binding rule: a credential is an authorization policy.

`Api/Modules/` has one folder per module: `Address`, `Calculators`, `Meetings`, `Onboarding` and
`Otp`. **`Calculators` has no endpoint:** it holds the engine's startup and its request and
response types, which `Onboarding` calls. The engine itself is the `Calculator` project.
`Core/Modules/Calculators/Refinancing/` holds the Director that turns a request into the engine's
inputs, and `Core/Modules/Calculators/` holds the module's service and ports, as every other
module does.

## Module docs

How each module behaves and why, one page per folder; read it before changing the module.

- `Address/`: [`address.md`](../../../../../docs/api/modules/address.md)
- `Calculators/`: [`calculators.md`](../../../../../docs/api/modules/calculators.md), [the engine](../../../../../docs/api/modules/calculator-engine.md)
- `Meetings/`: [`meetings.md`](../../../../../docs/api/modules/meetings.md)
- `Onboarding/`: [`onboarding.md`](../../../../../docs/api/modules/onboarding.md)
- `Otp/`: [`otp.md`](../../../../../docs/api/modules/otp.md)

## Where module code goes

A module is endpoint definitions and DTOs in `Api/Modules/<Module>/`, the service, domain types
and ports in `Core/Modules/<Module>/`, and the repository plus any external client in
`Infrastructure/`. The contract is the source of truth for the wire shape; see
[the contract pipeline](../../../../../docs/api/reference/contract-pipeline.md).

A module's tests go in one of the three projects under `tests/`, chosen by what the test
*needs* rather than by what it covers. Inside that project they go in the folder that mirrors the
`src/` folder owning the subject, so a `Core/Modules/Otp/` service is tested from `Modules/Otp/`.
A test whose subject is the solution's own shape goes in `Architecture/`. The `testing` skill
has the conventions the rest of the monorepo uses.

The sixth of the six binding rules (see [the deep reference](../../../AGENTS.md#deep-reference) in `apps/api/AGENTS.md`) comes from [`docs/api/shared/auth-guards.md`](../../../../../docs/api/shared/auth-guards.md):

6. **A credential is an authorization policy, never an endpoint filter.** An endpoint declares
   one with `.RequirePhoneVerifiedProof()`; an endpoint with no such call is public.
   `AuthorizationMiddleware` evaluates it before model binding, so **403 precedes 400**, and a
   caller without a credential learns nothing about what a valid body looks like. A filter runs
   after binding and validation.
