# onboarding

The pre-account funnel's five steps that are not the address or the OTP: the initial lead, the bank
list, the fixed expenses estimate, the calculation and the economic-check answer. Nobody has an
account. The calculation stores the case on a person row with no login and no contact, and answers
its id.

| | Guards and [rate limit](../shared/rate-limiting.md#the-policies) | Answers |
| --- | --- | --- |
| `POST /onboarding/lead` | none, `submitLead` | 204, always |
| `GET /onboarding/banks` | none, `listBanks` | 200, the bank names and the option for another bank, or 503 ([the bank list](#get-onboardingbanks)) |
| `POST /onboarding/fixed-expenses-estimate` | none, `estimateFixedExpenses` | 200, the estimate in whole kroner ([the estimate](#post-onboardingfixed-expenses-estimate)) |
| `POST /onboarding/calculate` | proof cookie, `onboardingCalculation` | 200, the figures, `persisted`, the goal kinds and `caseId` |
| `POST /onboarding/economic-check` | proof cookie, `economicCheck` | 204 once the request is admitted |

The proof cookie is the phone-verified proof `POST /otp/verify` sets ([proof chain](../shared/proof-chain.md)).
HubSpot is not configured in the prototype: `IHubSpotUpload` is `NullHubSpotUpload`, which drops every
lead, calculation and answer, and the bank list is served from the seed.

## What the calculation stores

`POST /onboarding/calculate` runs the [refinancing calculator](calculators.md) on the case the wizard
has collected, after the OTP step, and stores it. It takes:

| Field | Rule |
| --- | --- |
| the loans, `propertyValue`, `valueSource` and the rest of the calculator's request | as [the calculator's request](calculators.md#the-request-and-the-response), without a top-level `zipCode` |
| `email` | the contact step's address, at most 100 characters, because the proof carries only the phone |
| `consents` | one to ten decisions, as `POST /onboarding/lead` takes them |
| `property` | the `EnrichedPropertyInput` from `POST /address/enrich`, its `enrichmentData` capped at 32 768 serialized characters. Its `zipCode` is the postcode the step calculates with; a top-level `zipCode` is ignored. Its `squareMeters` is 0 to 9999 or null |
| `goals` | optional, the `GoalInput` list ([goals](#goals)). Omitted, it is empty |
| `household` | `adults` 1-2, the caller included, and `children` 0-10. Required |
| `bank` | optional: a name exactly as `GET /onboarding/banks` returns it. One the stored list does not name is dropped ([the bank on the calculation](#the-bank-on-the-calculation)) |
| `fixedMonthlyExpenses` | optional: the household's fixed expenses in kroner a month, 0 to 1 000 000 with at most two decimals |
| `income` | optional: `firstAdultGrossMonthlySalary` and `secondAdultGrossMonthlySalary`, each 0 to 10 000 000 kroner a month with at most two decimals, the caller first. A second salary for a household of one adult is a 400 ([the salaries](#the-salaries-on-the-calculation)) |

It answers the figures and loan counts the calculator answers, plus `goals`: the kinds it was sent,
in their order, `[]` when it was sent none, and never their free text.

```mermaid
flowchart TD
    Req(("POST /onboarding/calculate")) --> Calc["Director: calculate once"]
    Calc --> Bank["bank, if sent: look it up in platform.bank,<br/>dropped when not listed"]
    Bank --> Gate{"marketing consent?"}
    Gate -- "yes" --> Queue["Queue the calculation for HubSpot"]
    Gate -- "no" --> Person
    Queue --> Person["Create platform.person:<br/>no login, email, phone or name,<br/>claim_expires_at = proof expiry"]
    Person --> Writes["property, goals if any, loans,<br/>then the household and its income rows"]
    Writes -- "refused" --> F500["500, the person and earlier writes are kept"]
    Writes --> Run["Store the calculation as the onboarding run"]
    Run --> Ok(("200 figures, persisted, caseId"))
```

**The stored case.** After the calculation and the HubSpot write, the step creates a person with no
login and no email, phone or name. It writes the property, the goals when there are any, and the
loans through `OnboardingCaseService.WriteAsync`, then provisions the person's household through
`HouseholdService.CreateHouseholdAsync`, with an empty placeholder member for each adult and child
beyond the caller. The same write puts the bank on the caller and the adult placeholder, never on a
child, the fixed expenses on the household, and each salary as an income row on its adult. Last it
stores the calculation it answers with as the person's `onboarding` run, without calculating again
([calculators](calculators.md#what-is-stored)). It opens no registration and records no consent. Each
loan is stored under a new id whatever `id` the client sent, since every calculation stores a new
person. The property is stored valued at `propertyValue` under `valueSource`, in place of its own
`estimatedValue`, so the case's valuation is the one its run took.

Each loan row also gets `monthly_payment`: what the calculation says the loan costs each month today,
in whole kroner, which for a `car`, `consumer`, `student` or `family` loan is the payment the customer
stated. The total stays in the run's `current_monthly_payment`. Each loan is rounded on its own, which
moves the sum by up to half a krone per loan. Nothing reads the column yet.

**`caseId` is the person's id** and a bearer key to the case. `platform.person.claim_expires_at` is set
to the expiry of the phone proof the request carried, at most `OtpPolicy.PhoneVerifiedTtl` ahead. It is
never written to a log line, an analytics event or an exception message, and `PiiRedaction` filters a
`caseId` key on the way to Sentry.

**Failures.** A refused person or case write is a 500 `internal_error`, and what was written before it
is kept: the calculation compensates nothing, so every calculation leaves an anonymous person, one that
failed partway included, and nothing reuses it (D143). A refused property, goal or loan write answers
`OnboardingMessages.CaseWriteFailed`, and a refused household answers `HouseholdMessages.CreateFailed`.
A refused run store returns `persisted: false` with the stored case's `caseId`. A case the Director refuses is a
500 `internal_error`.

**The purge.** `UnclaimedCasePurge` deletes each anonymous person 30 days after its `claim_expires_at`
(D192). The job runs in the API at start and then daily, and in one transaction deletes every person
with no login and no completed onboarding whose claim expired that long ago, with its goals, runs and
loans, the properties only it holds, and its household with that household's placeholder members. A
failed attempt logs a warning with its reason and is retried after 30 seconds, 1 minute and 2 minutes.
Once every attempt failed, the run raises the Sentry issue `Unclaimed case purge failed`, checks in
failed to the cron monitor `unclaimed-case-purge` and leaves the cases to the next day's run.

The calculation hands a submission to the upload port. The prototype registers `NullHubSpotUpload`,
which discards it. Case persistence and the calculation response use Postgres and the calculator.

The proof buys the right to spend the `onboardingCalculation` limit, counted per proved number, and
its expiry bounds the claim.

## GET /onboarding/banks

`GET /onboarding/banks` answers the banks a customer can name as their current bank, `banks: [{ name }]`
in Danish alphabetical order (`da-DK`, so Æ, Ø and Å come after Z), and the option for another bank, HubSpot
value `Anden bank`, apart as `other: { name }`, null where HubSpot has none, so the web can offer it
only when no bank matches the search. It is matched on the value, which HubSpot never changes, so a renamed label
is still `other`. The names are the visible options of
the HubSpot contact property `beregner_voksen_1_nuvaerende_bank`, kept in `platform.bank` with each
option's `value` beside its label, because HubSpot refuses a write that sends the label.
`POST /address/enrich` reads the same rows as stored, without a refresh, to
[suggest the customer's bank](address.md#the-suggested-bank).

```mermaid
flowchart TD
    Job(("05:00 Danish time, daily")) -. the same refresh .-> Refresh
    Req(("GET /onboarding/banks")) --> Read["Read platform.bank"]
    Read --> Stale{"empty, or stored before<br/>the latest 05:00?"}
    Stale -- "no" --> Ok(("200 the stored names"))
    Stale -- "yes" --> Cooling{"a refresh failed<br/>in the last 60 min?"}
    Cooling -- "yes" --> Empty
    Cooling -- "no" --> Refresh["BankListRefresh: read the property,<br/>replace every row in one transaction"]
    Refresh -- "ok" --> Ok
    Refresh -- "failed" --> Issue["Sentry issue<br/>Bank list refresh failed"]
    Issue --> Empty{"rows stored?"}
    Empty -- "yes" --> Ok
    Empty -- "no" --> F503(("503 service_unavailable"))
```

`BankListRefresh` is one singleton for the daily run and the requests, so a request that arrives
while a refresh is running shares its outcome rather than starting another. The refresh drops the
options HubSpot hides, which are not offered to customers, so a hidden or deleted bank leaves
the list at the next refresh. A bank that disappears in HubSpot between two refreshes is still offered.
HubSpot accepts the value of a hidden option, so only a deleted one could be refused, and that window is
accepted. The daily run is registered only where a database is, and does not run at start: the first request after 05:00 refreshes instead. HubSpot's read has 3 s, so a request that
refreshes still answers before the web gives up. For 60 minutes after a failed refresh, a request
serves what is stored, or the 503, without calling HubSpot or raising an issue, and the first
request after that tries again. The 05:00 run tries even within those 60 minutes, so a HubSpot that
has recovered is picked up then. It retries a failed attempt after 30 seconds, 1 minute and 2 minutes,
each failed attempt logging a warning, and raises the issue and checks in failed to the cron monitor
`bank-list-refresh` only once every attempt failed. A request's refresh is never retried, since a customer
waits on it. A request arriving during one of the run's attempts shares it, and one arriving between
attempts falls in the 60 minutes after a failure, so neither waits out a retry. The failure time is held
in the singleton's memory, which is enough while the API runs one replica. The route has its own `listBanks` limit, since a request can call
HubSpot. The issue carries the exception type and, for a HubSpot failure, its kind and
status. The 503 raises no issue of its own. A request's failed refresh has raised one already, and the
daily run between attempts raises one only if its last attempt fails too. Without `HubSpot:AccessToken` every refresh fails, so the prototype serves the rows the seed put in `platform.bank` (`hubspot_banks.sql`, the 50 visible options of the HubSpot property), and an empty table answers 503.

## The bank on the calculation

`bank` is looked up in `platform.bank` as stored, without the refresh `GET /onboarding/banks` may run.
The name came from that route, which refreshes, so the calculation never waits on HubSpot's read. The
lookup runs after the calculation and before the HubSpot write and the store, so a calculation that
fails raises no bank issue. A bank never stops the calculation. A name the stored list does not hold,
the HubSpot value included, or a list that is empty or cannot be read, counts as no bank: nothing is
stored or queued for it, and one `Warning` with the reason (`not_listed` or `list_unreadable`) and
without the name records the drop. An unreadable list also raises a Sentry issue carrying only the reason,
since nothing else reports it. A request cancelled during the read stops there and raises none. A
customer who mistyped is not told. Without `bank`, the list is not read.

`platform.person.current_bank` holds the option's HubSpot value, not its label. HubSpot never
changes a value once created while a label can be renamed, and `platform.bank` is replaced whole on
each refresh, so the value is what still names the same option later, and it is what the HubSpot
write sends. There is no foreign key to `platform.bank` for the same reason.

## The salaries on the calculation

Each salary is rounded to whole kroner, ties up, and `NetSalary` in the `Calculator` project estimates
its net from that. It applies 2026's Danish salary tax at Copenhagen's municipal rate, every step
rounded to whole kroner as a payslip rounds it. A test locks every step of a payslip example of
35 000 kr., which nets 23 439 kr., and another checks the rates stay under SKAT's tax ceilings
(skatteloft), since `NetSalary` applies none. When SKAT publishes the next year's rates, the rates and
ceilings in `NetSalary` and that example are replaced together.

The pair is stored as one `platform.economy` row on its adult: the caller for the first salary and the
second adult's placeholder for the second. An adult without a salary gets no row. The same pair is
queued for HubSpot, so the store and the contact agree. A household of one has no second adult to hold
a salary, so a second salary sent with `adults: 1` is a 400 `bad_request` whose details name
`Income.SecondAdultGrossMonthlySalary`, the path the request's own field rules report under. A salary
of 0 is an answer and is stored and queued. A calculation without a salary leaves the contact's salary
as it was. A calculation for one adult likewise leaves an earlier second salary on the contact. The bound,
`PersonFieldRules.MaxIncomeMonthlyDkk`, is the one the person's income fields take, so a salary that passes here
can be stored there. Two decimals is what the database columns for salary and fixed expenses hold.

## POST /onboarding/fixed-expenses-estimate

`POST /onboarding/fixed-expenses-estimate` prefills the expenses step with what a household like the
caller's typically spends on fixed bills a month: `a + b × the household's gross monthly income`. It
takes `household` and `income`, the `HouseholdSizeInput` and `HouseholdIncomeInput` the calculation step
takes, with the same bounds and the same 400 for a second salary in a household of one. Each salary is
rounded to whole kroner as on the calculation, and the income is the sum of the salaries given, so a
household of two adults with one salary counts that salary. Without any salary, `income` omitted or null
included, the answer is `a` alone.
`FixedExpensesEstimate` holds the six groups, and two or more children share one:

| Household | a | b | Incomes in the data behind it |
| --- | --- | --- | --- |
| 1 adult, 0 children | 8 779 | 0.1381 | 28 000 - 100 000 kr. |
| 1 adult, 1 child | 6 462 | 0.1994 | 28 000 - 125 000 kr. |
| 1 adult, 2+ children | 3 377 | 0.2862 | 24 500 - 80 000 kr. |
| 2 adults, 0 children | 14 312 | 0.1031 | 38 000 - 198 000 kr. |
| 2 adults, 1 child | 11 391 | 0.1736 | 50 000 - 140 000 kr. |
| 2 adults, 2+ children | 11 973 | 0.1679 | 52 200 - 266 000 kr. |

The answer is rounded to whole kroner, half up, by `DisplayRounding`, and the web's expenses field takes whole kroner.
It stops at 1 000 000 kr., the most the calculation step takes for `fixedMonthlyExpenses`
(`HouseholdFieldRules.MaxFixedMonthlyExpensesDkk`), so a prefilled value can always be sent on. A household
reaches that cap at a monthly income from about 3.5 million kr. (1 adult, 2+ children) to about 9.6 million kr.
(2 adults, no children). The route has no credential, since the expenses
step comes before the phone check, and its own `estimateFixedExpenses` limit, like the bank list's.

## Goals

A goal is one of the purposes the wizard offers, stored on the person in `platform.goal`, one row
per goal. The kinds are `renovation`, `investing`, `room`, `purchase`, `overview`, `move` and
`other`. `GoalKind` is the C# list and `goal_kind_chk` mirrors it. A request binds `kind` as a
string under `[AllowedValues]`, because enum binding would also take a number or a comma list of
names. `freeText`, at most 2,000
characters (`LeadFieldLengths.GoalFreeText`), is required on `other` and refused on every other
kind, and a kind sent twice is a 400. `POST /onboarding/calculate` takes `goals`, stores them through
`save_onboarding_goals`, which replaces whatever the person had, and echoes their kinds. No response
publishes the free text. Under marketing consent the goals, free text included, are also queued for
HubSpot.

## Worth knowing

- `POST /onboarding/economic-check` stores nothing. Either answer sends two PostHog events:
  `onboarding_lead_submitted_full` with `accepted_economic_check`, since either completes the lead
  (D194), and `calculator_economic_check_accepted` or `_declined`; `false` is the declined check,
  not a 400. Both are keyed on the browser's PostHog id, which the web tier forwards as a header
  only with statistics consent, and without it nothing is captured (D193,
  [`analytics.md`](../shared/telemetry/analytics.md)). `email` is required because the proof
  carries only the phone. When the required `consents` grant `marketing_information`, by the rule
  `/onboarding/lead` uses, and `result` is present, the answer, yes or no, is queued for HubSpot
  under that email. `result` is the figure the caller was shown, and the browser leaves it out when
  the calculation failed: the events are still captured, and HubSpot gets nothing. Its fields are
  validated and never read. The response is 204 either way.
- `POST /onboarding/lead` is the contact step's lead, sent before the OTP step, so it has no
  credential and the rate limit is its only bound. It takes a `ContactInput` and `Attribution` plus
  a `Visit` (cookie consents, page, user agent, PostHog id), and hands them to `IHubSpotUpload` with
  the client IP the rate limiter keys on. The default, `NullHubSpotUpload`, drops the lead, which is
  what the prototype runs. Every string has a length cap (`LeadFieldLengths`), and one value over its
  cap refuses the whole lead, so the web cuts the user agent to 512 characters and drops any other
  tracking value over its cap. A lead without marketing consent never reaches the upload. The lead
  produces one PostHog event, `onboarding_lead_submitted_initial`, with `has_attribution`, true when a
  UTM parameter, a click id or `hutk` arrived. It is keyed on the browser's PostHog id, which the web
  tier forwards as a header only with statistics consent; without it nothing is captured (D193).
- An optional value-type field (`id`, `refinancingDate`) accepts an explicit null here. A bare `int`
  would store 0 instead of NULL, which is worse.
- Each of the case's writes is one `SECURITY DEFINER` function in its own `service_role` scope, so a
  failure halfway leaves a partial case rather than rolling back.
