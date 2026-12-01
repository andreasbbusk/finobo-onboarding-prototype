# RaadtilBolig (RTB)

RaadtilBolig is the external property-data provider. The API calls it for two things: address
autocomplete and property enrichment (the [address module](../modules/address.md)), and live
mortgage rates for the [refinancing calculator](../modules/calculators.md). The code is
`apps/api/src/FinoboPlatform.Infrastructure/Raadtilbolig/`.

```mermaid
flowchart LR
    Addr["address module"] --> Tr["RaadtilboligTransport"]
    Calc["refinancing calculator"] --> Tr
    Tr -- "Bearer token" --> RTB["api.raadtilbolig.dk"]
    Tr -.-> Cog["Cognito token endpoint"]
```

One transport sends every call. It fetches a Cognito client-credentials token, holds it until
`TokenExpirySkew` (30 s) before expiry, and presents it as a bearer token. The token holder is a
singleton, so autocomplete per keystroke does not fetch a token per request.

## Endpoints the API calls

| Endpoint | Method | Purpose | Called by |
| --- | --- | --- | --- |
| `v3/autocomplete/{query}` | GET | Address suggestions, rental and cooperative units included | `RaadtilboligClient.SearchAsync`, for `/address/search` |
| `v3/bolig/{slug}` | GET | The property behind a suggestion: type, area, value signals, registered loans | `RaadtilboligClient.FindPropertyAsync`, for `/address/enrich` |
| `v3/rates` | POST | Rate quotes for a principal on a property value | `RaadtilboligMarketAssumptions`, for the refinancing calculator |

The API calls no `beregn` endpoint. From `/v3/bolig` it binds only `address_link_status`, the
facts in `property` (`Payloads/HousingPropertyV3.cs`), from each of `registry_objects[]` its
`registry_kind` and the loans in `Payloads/HousingLoan.cs`, from each of `property_candidates[]` its
`property_type`, and `error.code`. Loans count only on a `matched` answer without an `error`, and only from a
record of kind `property`.

## Why v3, and what its answers mean

During the Tinglysning outage on 2026-11-16, v2 `/bolig` failed outright, so enrich lost the
property facts along with the loans. v3 answers 200 with the facts, `registry_objects: []` and
`error.code` `tinglysning_unavailable`: the facts come from BBR and the AVM, the loans from
Tinglysning, and v3 keeps them apart. That is why all three calls use v3, and why nothing falls
back to v2.

`address_link_status` says how well the address was tied to one property, and enrich acts on it:

| Status | Loans | Facts |
| --- | --- | --- |
| `matched` | published, from `property` records only | from `property` |
| `unresolved` | none | from `property` when it is set |
| `not_found` | none | from `property` when it is set |

`property: null` is a miss whatever the status and takes the address-only fallback, as does a 404.
Loans are never taken from an unresolved link, so a customer never gets another household's debt.
`property_candidates` are read for logging only: a candidate may be the whole building or another unit, so
none feeds the facts, the loans or the enrich answer. A miss carries whether the link was `unresolved` and
the candidates' known types, which only the calculation's
[incomplete-facts warning](../shared/hubspot-upload.md#the-incomplete-facts-warning) reads.

Only `registry_kind: property` loans count. `main_property` debt belongs to the association or the
building, not to the customer's home, and a wrong prefilled debt is worse than none. An andelsbolig
answered `unresolved` with `property: null` on a live call, where v2 had shown the same address as an
owner apartment with loans. That is the shape v3 gives a cooperative, and why unresolved is not
treated as a failure.

On `error` (Tinglysning unavailable) enrich publishes the facts with `[]`, does not store the
answer, so the loans return once Tinglysning does, and logs one warning carrying
`ProviderErrorCode`. It raises no Sentry Issue: an upstream outage is not ours to act on. The
contract has no field for "loans unavailable", so the web sees `[]` as it does for no loans.

Search sends no `owner_only`, so renters and andelsbolig owners can still find their address.
Rates send no `property_type`, so the provider's default (`house`) prices every property.

**Auth.** Cognito client credentials, with the id and token URL from `Raadtilbolig__CognitoClientId`
and `Raadtilbolig__CognitoTokenUrl` and the secret from Key Vault (`Raadtilbolig--CognitoClientSecret`).
The credentials go in the form body. Two of the three settings count as none, and an
unconfigured client fails every call as `not_configured`, which the address module reports as a
502 for a search and answers with the picked address alone for a lookup, each with a Sentry Issue.

**Timeouts and retries** (`RaadtilboligOptions`, whose timeout defaults are in `Timeouts`):

| Setting | Default | Meaning |
| --- | --- | --- |
| `AttemptTimeout` | 5 s | One search or rates attempt's wait for response headers. A property lookup has none: it is one attempt until `TotalTimeout`, unless it fails fast and is retried |
| `TotalTimeout` | 10 s | The transport's deadline for the whole call, including the token fetch, retry and reading the body |
| `MaxRetryAttempts` | 1 | One retry of a transient failure, GET only, with 250 ms backoff |
| `TokenTimeout` | 5 s | The Cognito call |

A 429 is never retried, so the rate limit surfaces instead of holding the call open. The
`v3/rates` POST is sent once, so a call the provider may count against the quota is never doubled.

**Budget on rates.** A calculation asks for one quote set, the variable one, inside one budget,
`Calculators:Refinancing:RaadtilboligRatesTimeout`, 3 s by default (`Timeouts.RaadtilboligRates`). A
slower provider delays the calculation by at most that. The principal asked for is the debt capped at the
lending limit (80 % of the uplifted value), because the provider appears to charge no
contribution above it.

| Set | Variants | Interest-only years | Term |
| --- | --- | --- | --- |
| Variable | `FKort`, `F1`, `F3`, `F5` | 10 | provider default (30) |

The calculation takes the cheapest usable quote of the set: lowest interest plus contribution,
among quotes that are available, with interest between 0 and 100 %, and a contribution above 0 and
at most 100 % (`Rates/CheapestQuote.cs`). The result is the all-in rate.

## Fields the code relies on

- `/v3/rates` quotes carry `interest_rate`, `contribution_rate`, `institute`, `loan_variant` and
  `available`. `interest_rate` and `redemption_rate` depend on institute and variant only;
  `contribution_rate` moves with LTV and property type. The API adds interest and contribution,
  because the configured fallback rate is all-in too.
- A `contribution_rate` of 0 is read as unknown, not as free, so the quote is skipped. When
  `rates-variable-m1.json` was recorded, Jyske FKort had 0 at every LTV tried, and its `monthly_cost`
  implied about 0.04 points more than interest plus contribution. A paired call on 2026-11-16 returned
  0.594 at m1's LTV, from v2 and v3 alike, so that quote now counts like any other.
- `/v3/bolig` value signals, in `property`: `predicted_total_purchase_sum` (an AVM), then
  `current_purchase_price` where `current_transfer_type` is a free-market sale, then
  `latest_property_valuation` (the public valuation). `Mapping/EstimatedValue.cs` is that ladder.
  A rung whose amount rounds to 0 or less counts as missing: a plot's AVM comes back as 0.
  Both vocabularies of the transfer type are accepted: snake_case in recorded responses and Danish labels live.
- `/v3/bolig` `registry_objects[].loans[]` lists every loan registered on that record, old liens
  included. It is the loan schema `/v2/bolig` had, and measured against advisers' figures for won
  deals (PLAT-637), its figures are RTB's own estimates:
  - `interest_rate` excludes the contribution on every measured loan. `contribution_rate` carries
    it separately, so the all-in rate is their sum. Bank loans carry a contribution of 0.
  - `principal_balance` assumes ten years interest-only from the loan's date, so a loan under ten
    years old shows its full principal whether it amortises or not.
  - `remaining_loan_term` is in years, with fractions such as 25.75.
  - `loan_variant` arrives as a plain string, never as the spec's object form: `Fastforrentet`,
    `Variabelt`, `F5`, `CITA6`, `CIBOR3`, `nationalbankensDiskonto` or
    `nationalbankensIndskudsbevisrente` on every measured loan. Advisers call the `CITA6` loans
    F-kort. `F5` came with v3, on a mortgage v2 called `Variabelt`.
  - `lender_vat` is the creditor's CVR, the underpanthaver's on an ejerpantebrev, and
    `registration_submitter_vat` the submitter's, each an integer or null. On the recorded
    mortgages the lender is the mortgage institute and the submitter a bank; on the recorded bank
    loans the lender is the bank. The API keeps both to match the customer's bank and never
    returns them.
- `/v3/bolig` `error` is absent on every live answer recorded. The spec gives it as
  `{ code, message }` with `registry_objects: []` when Tinglysning is unavailable, and
  `tinglysning_unavailable` as the only code. The answer is then published without loans and not
  stored, whatever the code ([the address module](../modules/address.md#when-the-provider-has-no-answer)).
  `message` is provider text and is never bound.

## Switch and fallback per environment

`refinancingMarkets` in `bicep/api.bicep` sets `Calculators__Refinancing__UseRaadtilboligRates` and the
benchmark fallback rate for each environment.

The same file sets `Raadtilbolig__CognitoClientId` and `Raadtilbolig__CognitoTokenUrl` in every
environment, so every environment uses one Cognito client. `appsettings.json` defaults the switch to off.

Whenever live rates are on and anything fails, the configured rate applies and the calculation
answers normally. That covers a refused call, a timeout, no usable quote, and a rate the engine
refuses. The API logs one `Warning` with a reason code and the status only (no rate, amount
or property value), and raises no Sentry Issue, because `MinimumEventLevel` is `None`. A
principal of 0 gets the configured rate without a request or a warning. The reason codes are in
`Rates/RatesFallbackReason.cs`. The market the engine receives carries its source, `Configured` or `Raadtilbolig`.

## Tests and fixtures

One recorded rate response, M1's, and the request that produced it are in
`apps/api/tests/FinoboPlatform.UnitTests/Modules/Calculators/Refinancing/RaadtilboligRates/`
(`rates-variable-m1.json`, with a `.request.json` beside it). It is scrubbed of addresses and
identifiers but otherwise untrimmed, so a replay parses the provider's whole shape, unknown fields
included. `RaadtilboligMarketAssumptionsTests` replays it and pins the cheapest quote of the set,
the 80 % cap, the fallback reasons and the one-warning rule. `CheapestQuoteTests`
pins the ranking and each unusable quote on small inline sets. In the recording the quote with the
lowest interest is also the cheapest and every quote is available, so a replay cannot catch a wrong
ranking or a skipped availability check.

Two recorded `/v3/bolig` answers with loans, `house-with-variable-mortgage.json` and `mortgage-and-bank-loans.json` in
`apps/api/tests/FinoboPlatform.UnitTests/Modules/Address/RaadtilboligBolig/`, are trimmed to the
fields the code binds and those the spec requires. Their addresses and points are fictive, their ids
fake, their facts the ones the earlier v2 recordings held, and their loan amounts and dates shifted.
`registrations[]` is emptied, and the people and document ids on each loan are gone. The `lender_vat` and
`registration_submitter_vat` values on each loan are typed in by hand, not read from a recording, so the replay pins the mapping and not what the provider sends.
`apartment.json` beside
them is synthetic: an earlier v2 recording's facts in the v3 envelope, because no v3 answer for an
apartment was recorded. `RaadtilboligClientTests` replays all three and pins the facts and the loans
each publishes. It also covers, on inline v3 answers, the link statuses, the registry kinds, an
andelsbolig's shape, a fixed rate, four loans in order and a synthetic `CITA6` loan;
`RaadtilboligMapperTests` covers the rules on single loans.

`tinglysning-unavailable.json` beside them is synthetic too: `house-with-variable-mortgage.json`
with `registry_objects` emptied and the spec's `error` added, its message invented, because no outage
answer has been recorded. `RaadtilboligClientTests` replays it for the facts without loans and the
one warning, and covers an unknown code on an inline answer.

`cooperative-unresolved.json` is synthetic, with a fictive address and fake ids: the shape of an andelsbolig
answer checked by hand in production, `unresolved` with `property: null` and two `housing_cooperative`
candidates, the cooperative (`scope: property`) and the flat (`scope: unit`). `RaadtilboligClientTests` replays
it for the miss and the candidates' types.

The spec's `Loan` is a `oneOf` whose second branch matches any object, so every loan the provider
sends matches both branches. A `nationalbankensDiskonto` variant is not in the spec's list either.
The live answers fail strict validation on those two points, and the recordings keep them as sent.

Each row below is one Raadtilbolig case and the test level that covers it. Change a row in the PR that changes the case or its test.

| Case | Behaviour | Test level |
| --- | --- | --- |
| S1 | A search match whose display text reads cleanly shows that text, with Danish letters. | .NET unit |
| S2 | A match where only the slug reads shows the address from the slug, with ø, æ and å as o, ae and a. | .NET unit |
| S3 | A match where neither reads shows what the customer typed. | .NET unit |
| S4 | A search row with no slug, or a slug enrich would refuse (L6), is dropped from the suggestions. | .NET unit |
| S5 | No match gives no suggestions. | .NET unit, .NET contract, e2e journey |
| S6 | Any search failure is a 502. The web shows its own outage text. | .NET unit, .NET contract |
| S7 | A query under 4 or over 200 characters, or one the allowlist refuses, is a 400 that never reaches Raadtilbolig. | .NET unit, .NET contract |
| L1 | A known property returns the home. | .NET unit, .NET contract, e2e journey |
| L2 | A 404 from Raadtilbolig, or an answer whose `property` is null at any link status, such as an andelsbolig's `unresolved` one, is a 200 with only the picked address: no type, area or value, and no loans. A pick where neither the label nor the slug reads as an address is a 404. | .NET unit, .NET contract |
| L3 | A timeout, a refused connection, a bad status, a body that is not JSON, or a new format is a 200 with only the picked address, as in L2. A 4xx, a body that is not JSON, a new format or a missing configuration also raises a Sentry error. The customer fills in the rest and moves on. A pick where neither the label nor the slug reads as an address is a 502. | .NET unit, .NET contract, e2e journey. Accepted gaps: no test for a refused connection, which takes the same path the outage journey checks. No journey for the web's error after the 502, because only an S3 search row leads to a pick that reads as no address, and outside Production such a row already makes search answer 500, since its postcode of 0 breaks the search contract. |
| L4 | More than 15 lookups a minute from one client are refused. | .NET contract |
| L5 | An answer with an `error`, as when Tinglysning is down, is a 200 with the home and no loans. It is not stored, logs one warning with the code and raises no Sentry error. | .NET unit, .NET contract |
| L6 | A slug outside lowercase a-z, digits and hyphens, with no letter or digit (such as `---`), or over 200 characters, is a 400 before the cache or Raadtilbolig. | .NET unit, .NET contract |
| L7 | A miss as in L2 tells the calculation's warning whether the link was `unresolved` and which known types its `property_candidates` carry. The customer sees nothing of it. | .NET unit, .NET contract |
| T1 | One of the nine known property types is filled in with its Danish label. | .NET unit. Accepted gap: 3 of the 9 labels are checked; a wrong label is visible and cheap to fix. |
| T2 | A type the API does not know becomes no type, for the customer to fill in. | .NET unit |
| T3 | No type is left for the customer to fill in. | .NET unit, e2e journey |
| M1 | An area from 0 to 9,999 m² is filled in. | .NET unit |
| M2 | No area, or one outside that range, is left for the customer to fill in. | .NET unit, e2e journey |
| V1 | Raadtilbolig's own estimate is the value, marked as an estimate. | .NET unit |
| V2 | With no estimate, a recent sale on the open market is the value, marked as an estimate. | .NET unit |
| V3 | With neither, a public valuation is the value, marked as an estimate. | .NET unit |
| V4 | With nothing above zero, such as a plot or a family transfer, the value is left for the customer to fill in. | .NET unit, e2e journey |
| R1 | A mortgage with a balance is kept. | .NET unit |
| R2 | A bank loan with a balance is kept. | .NET unit |
| R3 | A loan with no balance, such as an old deed, is dropped. | .NET unit |
| R4 | Any other loan type is dropped. | .NET unit |
| R5 | With more than 3 mortgages or 2 bank loans, the web keeps only those that fit. The API has no code for it. | web |
| R6 | A missing interest or contribution rate is passed on empty, for the customer to fill in. | .NET unit |
| R7 | A missing term is passed on empty and 0 is passed through; the web leaves 0 for the customer to fill in. A term out of range becomes 30 years. | .NET unit, web |
| R8 | A rate variant becomes fixed, variable or F-kort. | .NET unit |
| R9 | A value the web's rules refuse becomes a gap to fill in. The API has no code for it. | web |
| R10 | No loans at all gives an empty debt step. | .NET unit, e2e journey |
| R11 | Loans come only from a `matched` answer's records of kind `property`: none from an `unresolved` or `not_found` link, an ideal share, a cooperative or a main property. | .NET unit, e2e journey (the matched case only) |
| A1 | The street, postcode and city are read from the provider's text. | .NET unit |
| A2, A3 | The other ways the address parts are read, for display only. | .NET unit |
| F1 | Valuation year, last purchase date and construction year are sent to HubSpot only. | .NET unit |
| C1 to C4 | The 30-day cache reuses a fresh answer, and fetches again an old one, one in an outdated format, or a blob stored before registered loans were stored. An empty `registeredLoans` list is a hit. | .NET unit, .NET integration |

## Open questions for RTB

1. Pricing and quotas: what a call costs per endpoint, which rate limits apply, and whether a breach answers 429 with `Retry-After`. Responses carry no rate-limit header.
2. The default token carries `api/*`, and `api/property-data.read` is refused with `invalid_grant`. Can we get a scope without the customer, property, changeset and webhook writes?
3. Quotes stay available at an LTV far above 80 %, with lower contribution than at 61 %. Is that meant, and how is `contribution_rate` read there?
4. On F1/F3/F5 quotes `redemption_rate` runs below 100 but `total_costs` carries no price loss, unlike FKort and `Fastforrentet`. What does it mean on an F-loan?
5. Is `main_property` meant to carry the association's or building's debt, as v3 shows it on its own registry object? We read it that way and count none of it. Please confirm.
