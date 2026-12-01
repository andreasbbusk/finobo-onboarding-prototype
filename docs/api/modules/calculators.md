# calculators

The funnel's payoff for a caller with an account: `POST /calculators/refinancing` runs the
refinancing calculator and stores the run. Onboarding's `POST /onboarding/calculate` runs the
same arithmetic before an account exists and stores the run with the case, under the `onboarding` key
([the calculation step](onboarding.md#the-calculation-step)). The arithmetic itself, its rules and
how to change one are in [`calculator-engine.md`](calculator-engine.md); this page is the HTTP side
and what is stored.

## The route and the step that shares it

```mermaid
flowchart LR
    Calc["POST /onboarding/calculate"] -- "phone proof, per-proof limit" --> Map["RefinancingCalculatorFields.ToRequest"]
    Sig["POST /calculators/refinancing"] -- "session, per-account limit" --> Map
    Map --> Dir["RefinancingDirector"]
    Dir -- "onboarding" --> Case["OnboardingCaseService stores the case,<br/>then the run under key onboarding"]
    Case --> CalcAns["200, persisted and caseId"]
    Dir -- "signed in" --> Store["CalculatorsService stores the run under key refinancing"]
    Store --> SigAns["200, persisted"]
```

Both request types extend `RefinancingCalculatorFields`, which holds every field but the postcode. The signed-in
route binds `RefinancingCalculatorRequest`, which adds a top-level `zipCode`. Onboarding's calculation binds
`CalculateRefinancingRequest`, which adds `email`, `consents`, `property` and `goals` and takes the postcode from
`property.zipCode`. Each names its postcode through `CalculationZipCode`, and both map to the Director's
`RefinancingRequest` in one place, `ToRequest()`.

| | Credential | Limit | Stores |
| --- | --- | --- | --- |
| `POST /calculators/refinancing` | a session | `refinancingCalculator`, per account | the run under `refinancing`: its audit and figures |
| `POST /onboarding/calculate` | the phone proof | `onboardingCalculation`, per phone proof | the case on an anonymous person, and the run under `onboarding` |

## The request and the response

Both request types take these fields, which `apps/api/openapi.json` publishes. Anything outside these rules is a 400 `bad_request`.

| Field | Rule |
| --- | --- |
| `propertyValue` | at least 1 and at most `DanishKroner.MaximumAmount`, in kroner with at most two decimals |
| `valueSource` | `avm`, `last_sale` or `public_valuation` as `estimatedValueSignal` said, or `user_input` where the customer set the value (C12) |
| `zipCode` | signed-in route only: the property's postcode, 1000 to 9999. The engine calls it `Postcode` (C9) |
| `loans` | one to 13 `LoanInput` entries, at most three `realkredit` and two of every other category (`LoanFieldRules`, which `POST /onboarding/create-account` shares, published as `x-max-loans-per-category`) |

Each loan carries `category` (`realkredit`, `banklaan`, `car`, `consumer`, `student` or `family`), `remainingDebt`
with at most two decimals and `interestRate`, a percent from 0 to 100 with at most four decimals, as the database
keeps it. The rate is the all-in figure, interest plus contribution
("inkl. bidrag"), so 4.5 means 4.5 % (C22). `category` picks the loan's schema, one per kind
([`[JsonPolymorphic]`](../reference/schema-emission.md#a-request-with-one-schema-per-kind-jsonpolymorphic)),
and a field the kind does not take is a 400. A home loan, `realkredit` or `banklaan`, also requires
`remainingTermYears` (1 to 50), `rateType` and `repayment` and may carry a `note`, and a `realkredit` loan may also
carry `variableSubtype`, `otherVariableRateType` and `refinancingDate`. The other kinds take none of them
(C8) and require `monthlyPayment` instead, 0 or more kroner, which the run prices the loan at (C33). The onboarding
routes, which store the loans, store a term derived from that payment, null where it never repays the loan (C34,
C35); this route stores no loan rows. An `id` is optional and read by neither route. The free text is capped: `note` at 2,000 characters and
`otherVariableRateType` at 120 (`LeadFieldLengths`), on `POST /onboarding/create-account` too, which takes
the same `LoanInput`.

The response is the [figures](calculator-engine.md#the-figures),
`monthlySavings`, `yearlySavings`, `debtReduction`, `freeEquity`, `currentMonthlyPayment` and
`newMonthlyPayment` in whole kroner, and `loanToValue` as a fraction to 4 decimals, plus `persisted` and the
loan counts `currentLoanCount` and `newLoanCount`, as integers that nothing stores (C32). There is no per-loan
list on the wire.

## The mapping into the engine

`RefinancingCalculatorFields.ToRequest()` is the one place the fields are read. It makes the Director's
`RefinancingRequest`, which `RefinancingDirector` maps into the engine's inputs, filling a missing field with
its default. The engine has no rename: its types say "refinancing" too (C9). Rates come from Raadtilbolig
when the switch is on and from configuration otherwise, and a failed rates call gives the configured rate,
not an error ([`raadtilbolig`](../reference/raadtilbolig.md)).

## What is stored

The signed-in route stores its run under `refinancing`, and onboarding stores its own under `onboarding`. One
call, `platform.create_calculator_run`, writes three things in one transaction (C11).

```mermaid
erDiagram
    direction LR
    person ||--o{ calculator_run : "person_id"
    calculator_run ||--o| calculator_audit : "run_id"
    calculator_run ||--o| calculator_result_refinancing : "run_id"
    calculator_run {
        uuid id PK
        uuid person_id FK
        text calculator_key "refinancing or onboarding"
        timestamptz created_at
    }
    calculator_audit {
        uuid run_id PK,FK
        jsonb input "property, loans with loanId, market, zones, appliedDefaults, composition"
        jsonb output "the unrounded RefinancingResult"
    }
    calculator_result_refinancing {
        uuid run_id PK,FK
        text rules_version
        numeric current_monthly_payment "14,2"
        numeric new_monthly_payment "14,2"
        numeric monthly_savings "14,2"
        numeric yearly_savings "14,2"
        numeric debt_reduction "14,2"
        numeric free_equity "14,2"
        numeric loan_to_value "no fixed precision"
    }
```

| Table | Holds | Customer reads |
| --- | --- | --- |
| `calculator_run` | the run: person and `calculator_key` | `select own` |
| `calculator_audit` | the full engine input and unrounded result, enough to recompute the run | no grant and no policy |
| `calculator_result_refinancing` | one row per run: the figures and `rules_version` | `select own` |

Only the run onboarding stores can be recalled: `GET /onboarding/result` serves the newest `onboarding` run's
figures, without the loan counts. No route serves a `refinancing` run back, so `persisted: true` says the row
exists, not that anything reads it, and the audit is never read on a user path. The signed-in route calculates
what it is sent and reads nothing stored (C10). A run's loans carry their row id, or none where they were sent
rather than stored. The loans an onboarding run names are soft-deleted when a resubmit supersedes them and
never hard-deleted, so the audit's ids keep pointing at a row (C28).

**Onboarding calls this module too.** `POST /onboarding/create-account` runs the calculator after its writes,
stamping the run `onboarding`, so a later `refinancing` run cannot replace the result registration stored.
`POST /onboarding/calculate` has already calculated when it stores, so it hands the calculation to
`ICalculatorRunner.StoreForPersonAsync`, which stores it under `onboarding` without calculating again: the run
stored is the one the answer was built from, and the market is asked once.

## Rate limits and failures

The route names `refinancingCalculator`, counted per account, because a call can cost a Raadtilbolig rate
request ([rate limiting](../shared/rate-limiting.md#the-policies)).

| Operation | What the caller gets |
| --- | --- |
| Person lookup, in the caller's scope | 500 `internal_error`, cause logged |
| Calculation, a case the Director refuses | 500 `internal_error`, and a Sentry Issue, as on `POST /onboarding/calculate` |
| Atomic persist of the run | 200 with `persisted: false`, plus a Sentry Issue |

A failed persist is not fatal, because the figures are already right. A missing person row is the 404 that
sends a caller back to onboarding, and a refused lookup is a 500, because a 4xx never reaches Sentry. A request
the Director refuses is a defect, since the validation admits only what the engine takes: `RequireCalculated()`
throws `InvalidOperationException`, which is no `AppException`
([`sentry/issues.md`](../shared/telemetry/sentry/issues.md#the-4xx-versus-5xx-seam-and-the-one-thing-it-also-catches)).

`CalculatorRunFailure` carries exactly three fields, SQLSTATE, message and hint, and that whitelist is the
GDPR control: Postgres puts row values in `detail`, and those are a customer's payments and equity. Npgsql's
`Include Error Detail` is off as a second barrier, and the Sentry scrubber filters `detail` as a backstop
everywhere but an error event's own fields, which [may keep it](../shared/telemetry/sentry/pii-scrubber.md#what-an-error-event-may-keep).

The route is not served without `UsePlatformAuthorization()`: it declares a policy, so the framework refuses
it with a 500 (D71). The kroner cap is `DanishKroner.MaximumAmount`, shared with onboarding.
