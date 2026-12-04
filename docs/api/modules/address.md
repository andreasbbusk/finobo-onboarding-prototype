# address

Danish address autocomplete, and what Raadtilbolig knows about the address the customer picked.
Two endpoints, no session, and one third party on the critical path of onboarding. In the prototype
that third party is [a seeded stand-in](#seeded-mode).

```mermaid
flowchart TD
    Search(("GET /address/search")) --> SBind["query: 4 to 200 characters<br/>from the allowlist"]
    SBind -- "anything else" --> S400["400 bad_request"]
    SBind --> Token["Cognito token: held until<br/>30 s before it expires"]
    Token --> Auto["GET /v3/autocomplete/{query}"]
    Auto -- "no answer, or a shape that moved" --> S502["502 bad_gateway"]
    Auto --> SOk(("200 suggestions"))

    Enrich(("POST /address/enrich")) --> Slug["slug: up to 200 characters<br/>of a-z, digits and hyphens"]
    Slug -- "blank or malformed" --> E400["400 bad_request"]
    Slug --> Cache[("property_enrichment_cache,<br/>one 30-day row per address")]
    Cache -- "a live row the contract accepts" --> EOk(("200 property,<br/>registeredLoans, suggestedBank"))
    Cache -- "miss, expired, or a blob that no longer fits" --> Bolig["GET /v3/bolig/{slug}"]
    Cache -- "miss, with no credentials configured" --> Issue
    Bolig -- "a 4xx, a body that is not JSON,<br/>or a shape that moved (loans included)" --> Issue["Sentry error: kind, status and slug"]
    Issue --> Pick["The picked address alone,<br/>never stored"]
    Bolig -- "a timeout, no connection or a 5xx" --> Pick
    Bolig -- "404, or no property" --> Pick
    Bolig -- "facts with an error set,<br/>as when Tinglysning is down" --> Partial["The facts, registeredLoans: [],<br/>never stored. Warning log line: the code"]
    Partial --> EOk
    Pick --> EOk
    Pick -- "neither label nor slug is an address" --> EErr["502 bad_gateway or 404 not_found"]
    Bolig --> Write["Upsert the row on its address"]
    Write --> EOk
```

Both routes are unguarded: they run in onboarding before any session exists, so the per-IP
`addressSearch` and `addressEnrich` limits stand in for a credential ([rate limiting](../shared/rate-limiting.md#the-policies)).

Råd til Bolig refuses some characters and over-long URLs with a 4xx, which would read as an outage, so
the API answers 400 `bad_request` before calling it for anything outside the allowlist or over 200
characters. A search query may hold letters (accents included), digits, whitespace and
`` . , - ' ’ ‘ ´ ` – & ( ) ½ ``, and needs a letter or digit. An enrich slug, checked before the cache,
may hold lowercase `a-z`, digits and hyphens, the alphabet every slug search returns is in, and needs a
letter or digit.

## Seeded mode

`Raadtilbolig:Seeded=true` makes the prototype run with no provider credentials. The embedded
`Raadtilbolig/Seed/homes.bin` provides the small standalone catalog and five fictional cases.
When `Raadtilbolig:AddressCatalogPath` is set, the API searches a read-only SQLite snapshot of all
1,828,876 active addresses in postcodes 6000–9990, including apartment floors and doors. The API
Docker build generates this file and configures the path. Both modes use `SeededRaadtilboligHandler`.

| Call | The seeded answer |
| --- | --- |
| the Cognito token call (`/oauth2/token`) | a token valid for an hour |
| `GET /v3/autocomplete/{query}` | up to ten matching addresses, or 404 when none match |
| `GET /v3/bolig/{slug}` | property facts and any example loans, or 404 for an unknown slug |

The snapshot stores the address's own BBR unit area and the construction year of its building when
there is one active unit match. The address lookup still works if BBR has missing or ambiguous
information. A confirmed owner-apartment relation distinguishes owner apartments from other flats.

For eligible homes, the estimate multiplies the residential area by the area's realized sale price
per square metre for the same property category and rounds to DKK 10,000. The example mortgage is
60% of that value, rounded down to DKK 1,000, with 25 years left (an editable assumption, since BBR has no loan dates) and a 5.36% fixed rate. The rate is
[Nationalbank's October 2026 average](https://www.statistikbanken.dk/DNRNURI) for household loans in DKK with a
fixation over 10 years. It already includes the administration rate (bidrag). The user can edit the example, add loans and confirm the repayment choice in the
existing flow. Known rentals and homes without enough information have no example mortgage.

Sources are the [DAR address snapshot](https://datagrundlag.dk/data/dar/adresse/) from 22 November 2026,
the BBR snapshots for [units](https://datagrundlag.dk/data/bbr/enhed/),
[buildings](https://datagrundlag.dk/data/bbr/bygning/) and
[owner-apartment relations](https://datagrundlag.dk/data/bbr/enhedejendomsrelation/) from 29 November 2026
via MapCentia, and [Finans Danmark's Q4 2025 sale prices](https://finansdanmark.dk/media/o1bpw4dl/mubmsudgivelsetabel1-9v90202603091.pdf)
for houses, owner apartments and holiday homes. The register data comes from Klimadatastyrelsen and
Vurderingsstyrelsen via Datafordeleren.

To generate the same snapshot on a local machine, run from the repo root:

```sh
python3 -m venv /tmp/finobo-address-build
/tmp/finobo-address-build/bin/pip install duckdb==1.4.5
/tmp/finobo-address-build/bin/python apps/api/address-catalog/build.py /tmp/finobo-addresses.sqlite
```

Set `Raadtilbolig__AddressCatalogPath=/tmp/finobo-addresses.sqlite` when starting the API in seeded
mode. The build downloads the pinned public snapshots. Running the API reads the SQLite file
locally. With no catalog path, the API uses the compressed standalone seed.

## The Cognito token is held for the whole process

Every Raadtilbolig call presents a bearer token from a Cognito client-credentials exchange.
`RaadtilboligAccessTokens` is a **singleton**: a scoped holder would fetch a token per request
and hit Cognito's own rate limit under exactly the traffic autocomplete produces. The tests count
fetches rather than look for a cache, because a scoped holder has a cache too, just an empty one
each time. The token counts as spent 30 seconds before its stated expiry, and one issued without
`expires_in` is held for an hour.

## Deadlines and the one retry

| | |
| --- | --- |
| Per search attempt, until the headers arrive | 5 s |
| Per property lookup attempt | none: one attempt runs until the call deadline |
| Whole call, token fetch included: attempts, retry and body | 10 s |
| Retries | 1, after 250 ms, exponential with jitter |
| Cognito token call, body included | 5 s, no retry |

The whole-call deadline is the transport's own, over the token fetch and the call, so a slow token
cannot push the answer past 10 s. The Cognito client's deadline is its `HttpClient.Timeout`. Both
span the body, because a resilience-pipeline timeout ends at the headers and `HttpClient` reads
the body after that. So a provider that sends headers and then stalls is cut off at the
whole-call deadline, without a retry. A stalled Cognito call holds the token gate, and its
deadline releases it. The adapter tells an expiry from the caller giving up by the caller's own
token. One retry is the most autocomplete can afford, since each attempt holds a request open. A
429 is not retried: the retry honours `Retry-After`, which would hold the request until the total
timeout expired.

A property lookup normally answers in about 5 s, so a 5 s attempt would throw away its slower
answers, Raadtilbolig's partial one included. It gets the whole 10 s as one attempt instead, and
only a failure that comes back before then, such as a 5xx or a refused connection, is retried. A
lookup that hangs is ended by the whole-call deadline, 10 s after the call started however long
the token took, and enrich then answers with the picked address alone and raises nothing beyond
the adapter's log line ([below](#when-the-provider-has-no-answer)). The web's own timeout has to
be longer than that 10 s, or the customer sees the web give up instead.

## What a failure carries

`IAddressProvider` never throws for a provider failure. The adapter returns a failure kind
(timeout, network, not configured, HTTP, invalid body, unexpected shape, not found) and logs it, and
`AddressService` answers every one of them [the same way](#when-the-provider-has-no-answer). One more
kind, incomplete, comes with an answer: the provider said part of it is missing
([below](#when-the-provider-has-no-answer)). The kinds are for the operator, since a
stalled, a rate-limited and a changed provider need different fixes. To tell "not JSON" from
"JSON that no longer binds", the adapter parses to a `JsonDocument` before it binds. The "not
found" kind is a slug with no URL-addressable segment, refused before any token fetch or
socket — not the provider's own 404, which the adapter returns as a plain miss (below).
`AddressService` answers such a query or slug with the 400 above before any call, so no request
reaches that kind today.

Every field on a failure is PII-free by construction: no query, no slug, no address. The adapter's
failure line adds the query or slug the call is for, the one way to recreate it, and a call that
answers writes no failure line ([logs](../shared/telemetry/sentry/logs.md)). A drifted payload is reported as one
`path:code` pair such as `0.address.slug:invalid_type`. A null `address` or `address_slug` in a
property answer is drift too, while an autocomplete row with no `address`, a null slug or a slug
enrich would refuse is dropped and the search goes on.

A search that finds nothing is a success: the provider answers an unknown autocomplete query with
404, and search reads that as no matches. Search includes rental and cooperative units, so renters
and andelsbolig owners find their address too. A row without a `property_id`, such as a rental
unit, is still a suggestion, since search reads only the slug and the text. A 404 from the property
lookup is a miss, which raises no Sentry error. Collapsing a failure into a miss would hide an outage.

## When the provider has no answer

Onboarding must not stop because Råd til Bolig is down, so when the property lookup fails, times out
or [misses](#what-a-failure-carries), enrich still answers 200. The property carries only the
address the customer picked: `displayLabel` when it reads as `street, 1234 city`, otherwise the
slug, cased as a suggestion is.
`propertyType`, `squareMeters`, `estimatedValue` and `bbrNumber` are null, `estimatedValueSignal` is
absent and `registeredLoans` is empty. `enrichmentData` holds only the slug, so
`POST /onboarding/calculate` can still look the facts up by it.

The fallback is never stored, because a stored row would hide the provider's answer for 30 days. A
failure that is ours to fix, a 4xx, a body that is not JSON or has changed shape, or a missing
configuration, raises a Sentry error through `IIssueReporter`, carrying the failure kind, the status
and the slug, which an error event may keep
([what an error event may keep](../shared/telemetry/sentry/pii-scrubber.md#what-an-error-event-may-keep)). A timeout, no connection and a 5xx are Råd til Bolig's outage
and raise nothing beyond the adapter's log line, and a miss raises nothing. The service says beside the
fallback whether the provider failed or missed, and only `POST /onboarding/calculate` reads it, for its
incomplete-facts warning. Where neither the label
nor the slug reads as an address the contract takes, enrich answers as before: 502 for a failure,
404 for a miss. Search answers 502 for any failure. A 502 that is Råd til Bolig's outage raises no
Issue ([the seam](../shared/telemetry/sentry/issues.md#the-4xx-versus-5xx-seam-and-the-one-thing-it-also-catches)).

When Tinglysning is down, `/v3/bolig` still answers 200 with the facts, `registry_objects: []` and an
`error` that names the missing data. Enrich then answers 200 with the property as usual and
`registeredLoans: []`. Every error code is read this way, and any loans sent beside one are dropped,
since they may be incomplete. The answer is never stored, so the loans come back as soon as
Tinglysning does, and until then each lookup calls Råd til Bolig again. The adapter reports the
provider error code in a warning. A Tinglysning outage raises no Sentry Issue.

## The cache

`platform.property_enrichment_cache` is shared across users and `authenticated` has neither a
grant nor a policy on it, so both operations run as the backend. The write is `insert … on conflict (address) do
update`, which keeps one row per address and refreshes `created_at`. A stored blob that no longer
satisfies the contract is a miss, so a shape change heals itself on the next enrichment. A
refused cache read or write is not fatal: it logs three whitelisted database fields at `Warning`
and raises no Sentry Issue, because Postgres's `Detail` carries row values.

A row also holds the provider's facts the contract does not publish: the public valuation and its
year, the last purchase date and the construction year. The enrich response never carries them.
`POST /onboarding/calculate` reads them by the slug the caller echoes and hands them to the upload port.
The prototype's `NullHubSpotUpload` discards the submission.

The row holds the registered loans too, and lives 30 days because of them. The property shares
that lifetime rather than the row carrying a second expiry. A row stored without the loans is a
miss, so it is fetched again.

## The registered loans

The enrich response carries `registeredLoans` beside `property` rather than inside it, because the
client sends `property` and the selected loans separately to the calculation endpoint. The loans come from `/v3/bolig`'s
`registry_objects[]`, and only from a `matched` answer's records of kind `property`, in the
provider's order. An `unresolved` or `not_found` link may be another household's, so that answer
publishes its facts with no loans and is stored like any other. An ideal share's, a cooperative's or
a main property's loans are not the owner's own, and never count. Each entry is a mortgage or a
bank loan, mapped to the fields a `LoanInput` takes:

| Field | From | Rule |
| --- | --- | --- |
| `category` | `loan_type` | `Realkredit lån` is `realkredit`, `Bank lån` is `banklaan`, any other type is left out |
| `remainingDebt` | `principal_balance` | kroner to two decimals, ties away from zero; a loan whose balance is null or rounds to 0 is an old lien, not debt, and is left out |
| `interestRate` | `interest_rate` + `contribution_rate` | percent to two decimals, ties away from zero; null when either part is missing |
| `remainingTermYears` | `remaining_loan_term` | whole years, ties up; 0 stays 0, and a term outside 0 to 50 becomes the 30 a Danish mortgage runs |
| `rateType` | `loan_variant` | `Fastforrentet` is `fast`, any other variant is `variabel`; absent where there is no variant |
| `variableSubtype` | `loan_variant` | `CITA6` is `F_KORT`, which advisers call F-kort; absent on any other variant, `F5` included, since `F_KORT` is the only subtype the contract has |
| `refinancingDate` | `refinance_date` | as sent |
| `lender` | `lender` | as sent, for display only; Sentry scrubs the key |

Each loan also keeps two CVRs, as eight digits of text, on the stored loan and in the cache: the
creditor's from `lender_vat`, the underpanthaver's on an ejerpantebrev, and the submitter's from
`registration_submitter_vat`. Only a whole number from 10000000 to 99999999 is a CVR; any other
value, text or a decimal included, is none and never fails the lookup. They are kept only to match
the customer's bank and are never returned.

There is no `repayment`. Råd til Bolig assumes ten years interest-only on every mortgage, so the
value would say interest-only on almost every loan under ten years old, whether it amortises or
not. `rateType` and `variableSubtype` are absent rather than null where they do not apply, because
`LoanInput` takes them that way: an explicit null there is a 400. Any other field the provider does
not send is null. An empty list means none Råd til Bolig knows of, or that it did not answer, not
that the property has no debt. Debt, rate and term are Råd til Bolig's
estimates ([what they mean](../reference/raadtilbolig.md#fields-the-code-relies-on)), and their
schema descriptions say so.

Before a registered loan goes to `POST /onboarding/calculate` as a `LoanInput`, the client drops
`lender`: every loan carries it, null included, and the generated `LoanInput` is a strict object
that refuses the key. The client also fills a null `interestRate` and a null or 0
`remainingTermYears`, since `LoanInput` requires a rate and a term of at least 1 year.

A loan that does not bind, a rate sent as text for instance, fails the whole property answer as a
shape that moved. `/address/enrich` then answers with the picked address alone, and
`POST /onboarding/calculate` leaves the property facts out of its upload submission.

## The suggested bank

`suggestedBank` sits beside `registeredLoans`: the bank from
[`GET /onboarding/banks`](onboarding.md#get-onboardingbanks) the loans point to, as `{ name }`, so the web
can preselect it, or `null`. It is worked out on every answer, a cached one included, from the loans
and `platform.bank` as stored, and is never stored itself, because the bank list is replaced every day
while a cache row lasts 30 days. Enrich never refreshes the list and never calls HubSpot.

Each loan offers one of [the CVRs it keeps](#the-registered-loans). A mortgage offers its submitter's,
because its lender is the mortgage institute and the submitter is usually the customer's bank. A bank
loan offers its lender's. Neither falls back to the other. Every mortgage comes first, in the provider's
order, then every bank loan, and the first CVR equal to a listed bank's HubSpot value wins. A CVR the
list does not hold suggests nothing, and `Anden bank`, whose value is no CVR, is never suggested. With
no CVR at all, as after a provider failure or a Tinglysning outage, the answer is `null` and the list
is not read.

A list that cannot be read gives `null` too, and enrich still answers 200. It logs one `Warning` and
raises a Sentry issue, both carrying only the reason, `list_unreadable`, as
[the calculation](onboarding.md#the-bank-on-the-calculation) does for the same failure.

## Worth knowing

- `enrichmentData` is capped at 32 768 serialized characters, because the client echoes it back
  into registration. JSON Schema cannot express that, so `EnrichedPropertyRules`, the contract
  overlay and `CrossLanguageContractTests` hold the three copies together.
- `EnrichedPropertyRules` restates the address, zip and city bounds instead of sharing the
  person contract's. The two bound different things — what a caller writes to their own row,
  and what a third party puts on the wire — so sharing one constant would loosen both together.
- `squareMeters` is the provider's weighted area rounded to whole square metres, published only
  from 0 to 9999 and `null` outside that. The client echoes the property into
  `POST /onboarding/calculate`, whose input takes the same range, so it accepts any size this
  endpoint publishes.
- The value ladder is the model estimate, then the last free-market sale, then the public
  valuation. A rung whose amount rounds to 0 or less counts as missing. The enrich response
  publishes the rung as `estimatedValueSignal` (`avm`, `last_sale`
  or `public_valuation`, absent where there is no estimate), and `enrichmentData.signal` records
  it too. `estimatedValueSource` is never set on a response. Only the web sets it, to
  `user_input`, when the customer corrects the value. The web then sends the calculator
  `valueSource`: `user_input` where the customer corrected the value, otherwise the signal.
- The provider's slugs are ASCII-folded and its display text is not, so every mapping reads the
  text first and falls back to the slug. A property type the provider adds later degrades
  rather than failing the call.
- An unconfigured integration still registers, and search answers 502 while enrich answers with
  the picked address alone, so one missing secret does not take the whole API down.
- These choices have no recorded reason: rounding ties up rather than to even, the Cognito
  credentials in the form body rather than a Basic header, and an unparseable address publishing
  an empty street rather than a 502.
