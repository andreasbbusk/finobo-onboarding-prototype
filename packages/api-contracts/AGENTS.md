# AGENTS.md — packages/api-contracts

The single public transport boundary between the backend and its clients. Every request and
response shape `apps/web` uses comes from `generated/`, which orval builds from
`apps/api/openapi.json`, which `dotnet build` emits from the .NET endpoints. The .NET code is the
only source, and nothing hand-written restates a shape the spec carries.

|                 | `generated/` — orval output                                                     | `shared/` and `overlays/` — hand-written                                                                                                                                              |
| --------------- | ------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Serves          | every API call `apps/web` makes, and the request and response schemas it parses | what the spec cannot carry: cookie and header names, the error codes and envelope, the phone format, the password policy, the proof vectors, and the rules JSON Schema cannot express |
| Entry points    | `./generated/{client,zod,routes,loan-limits}`                                   | `./shared`, `./overlays`, beside `./client` (the transport)                                                                                                                           |
| Source of truth | `apps/api/openapi.json`                                                         | the file itself                                                                                                                                                                       |
| Edit it?        | **never** — the next `pnpm generate` overwrites it                              | yes                                                                                                                                                                                   |

The generated set describes the whole product surface, 48 operations across `address`,
`auth`, `calculators`, `dashboard`, `health`, `household`, `meetings`, `onboarding`, `otp` and
`person`.

Why orval and Zod, how the emitters work and how the breaking-change gate picks its base:
[the client half of the contract pipeline](../../docs/api/reference/contract-pipeline.md#the-client-half-packagesapi-contracts).

## Rules for `shared/`, `client/` and `overlays/`

- Contain **only** what has no place in the spec; a request or response shape does not
  belong here.
- zod is the only runtime dependency.
- Breaking one breaks every consumer: change the API and all consumers together, in the
  same PR.

## What has no OpenAPI counterpart and stays hand-written permanently

`shared/{errors,headers,phone,onboarding-cookies,password}.ts` — cookie names,
header constants, the error codes and the envelope, the `details` of the password
change's 401, `normalizeDanishPhone`, the password policy the overlay reuses. None of it is a request or a response shape, so no document
describes it.

## The four CI gates

All four are in [`.github/workflows/ci.yml`](../../.github/workflows/ci.yml).

| Gate            | Where                 | Fails when                                                                                                                                                                                                                                                                                                                                                                  |
| --------------- | --------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Spec drift      | `api-test` job        | `openapi.json` in the tree differs from what `dotnet build` emits                                                                                                                                                                                                                                                                                                           |
| Generated drift | `contracts-check` job | regenerating changes anything under `packages/api-contracts`                                                                                                                                                                                                                                                                                                                |
| Breaking change | `contracts-check` job | the spec diff against the pull request's **direct base** removes an operation, removes a required response field, or adds a required request field. In a native stack that base is the layer below, not the stack trunk. Advisory — the `contract-breaking-change` label waives the failure but never hides the finding; put it only on the layer that introduces the break |
| Contract tests  | `api-test` job        | any endpoint response fails its schema (`ResponseContractTests`)                                                                                                                                                                                                                                                                                                            |

**What the breaking-change gate cannot see.** It compares only the top-level
`required` list of the JSON request body and of the lowest 2xx response, flattened one
level through `allOf` (`scripts/openapi-breaking-change.ts:80-137`). A required field
added or removed inside a nested object, a narrowed type or enum, a changed status
code, and a new required query, path or header parameter all pass it green. Those are
the reviewer's to catch in the `openapi.json` diff.

**Behind a break.** The same detector runs in the required `contracts-behind` check
(`.github/scripts/contracts-behind.sh`), from a PR's merge base to `staging`, with no
waiver: the label lets the PR that makes a break merge, not the branches behind it.
[`docs/build-infra.md`](../../docs/build-infra.md#required-status-checks) has how it runs.

## The smoke file

`apps/web/src/lib/api/generated-contracts.smoke.ts` imports all five subpaths —
`/client`, `/generated/client`, `/generated/zod`, `/generated/routes`, `/overlays` —
and asserts their shapes at compile time. Real code consumes the other four;
`/generated/routes` has no other consumer, so this file is what proves that subpath
resolves under `apps/web`'s typecheck and boundary lint. Do not rename it with a leading
dot: a dot-prefixed file falls outside that app's tsconfig `include`, so typecheck
would never read it. `/generated/loan-limits` is not in it: the debt step
(`apps/web/src/features/onboarding/lib/loans.ts`) imports it, and that proves the subpath.

## `generated/` — the orval pipeline

- Regenerate with `pnpm --filter @finobo/api-contracts generate` (orval, then the constant
  emitters, then prettier over both output trees, last, so the format and drift gates agree on
  the bytes).
- The generator is orval, emitting Zod schemas, not types only: kubb silently dropped the numeric
  bounds on the money path, and types-only would delete the validation `apps/web` parses with.
- No document here names the orval version: `pnpm-lock.yaml` plus CI's `--frozen-lockfile` pins
  it, and the generated-drift gate catches a bump that changes the output.
- A wrong **nullability or optionality** in a generated schema is a defect in the .NET DTO, not a
  limitation of orval ([the matrix](../../docs/api/reference/schema-emission.md)). A rule JSON
  Schema cannot express (a `.trim()`, for example) is the .NET side's to enforce. Do not "fix" a
  DTO to match a generated schema that cannot express the rule; that inverts the direction.
- **An endpoint's `operationId` is the name of its route constant** (decision N11). `getHealth`
  becomes `GET_HEALTH_ROUTE`, so an endpoint that wants `ME_ROUTE` declares
  `operationId: "me"`. The emitter refuses an operation with no id, a duplicated id, and two ids
  that would collide on one constant.
- `MAX_LOANS_PER_CATEGORY` in `generated/loan-limits.ts` is for the client's own check. No
  generated schema enforces it, so the API still answers 400, and `CrossLanguageContractTests`
  pins it against `LoanFieldRules`.

## Nested AGENTS.md

Folder-specific rules live next to the code they govern. Read the one for the folder you touch.

- [`client/AGENTS.md`](client/AGENTS.md) — the hand-written `apiFetch` mutator and its transport seam.
- [`overlays/AGENTS.md`](overlays/AGENTS.md) — the rules OpenAPI cannot express, and the overlay hazards.
- [`__fixtures__/AGENTS.md`](__fixtures__/AGENTS.md) — what the fixture document is for.
