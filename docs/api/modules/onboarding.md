# onboarding

The moment a pre-account caller becomes an account. The calculation step stores the case on a person
row with no login and no contact, and answers its id. `create-account` writes everything the
wizard collected onto a person row with **no login** and opens a registration at the tenant.
`confirm-account` takes the eight-digit code that was mailed, links the account to that
person and closes the wizard's write window. Nothing outside Postgres exists until the second
request, which is why the first one needs no compensation.

The registration this pair opens is the `onboarding_sign_up` kind, and only `confirm-account`
takes it, because only this confirm stamps the completion. The two kinds, the attempt charge and
the hidden password are in [registration](auth-registration.md).

```mermaid
flowchart TD
    Req(("POST /onboarding/create-account")) --> Guard["PhoneVerifiedProof policy"]
    Guard -- "no live proof" --> F403["403 forbidden"]
    Guard --> Match{"proof phone equals<br/>contact phone?"}
    Match -- "no" --> M400["400, verification does not match"]
    Match --> Plus{"a plus address<br/>this environment refuses?"}
    Plus -- "yes" --> P400["400 bad_request on email"]
    Plus --> Person["Create platform.person, no login"]
    Person --> Writes["Four service_role writes:<br/>property, goals, loans, contact"]
    Writes -- "refused" --> Keep["500, or 404 on P0002.<br/>The person row is kept"]
    Writes --> Run["Run the calculator, store the run"]
    Run --> Open["Tenant: signup start, then challenge"]
    Open -- "address already has an account" --> E409["409 conflict"]
    Open --> Opened(("202 flowId"))

    Opened -.-> Code(("POST /onboarding/confirm-account<br/>with the mailed code"))
    Code --> Finish["Tenant: code, hidden password, token"]
    Finish -- "refused" --> C400["400, invalid or expired code"]
    Finish --> Link["Link the account to the person"]
    Link --> Stamp["Stamp phone_confirmed_at<br/>and onboarding_completed_at"]
    Link -- "refused" --> Comp["Delete the account, keep the person,<br/>answer the original failure"]
    Stamp -- "refused" --> Comp
    Stamp --> Name["Graph: write the name onto the account"]
    Name --> Ok(("201 user, session"))
```

The two above share the funnel with the initial lead, the bank list, the fixed expenses estimate, the calculation
step, a result read and the economic-check answer.

| | Guards and [rate limit](../shared/rate-limiting.md#the-policies) | Answers |
| --- | --- | --- |
| `POST /onboarding/lead` | none, `submitLead` | 204, always |
| `GET /onboarding/banks` | none, `listBanks` | 200, the bank names and the option for another bank, or 503 ([the bank list](#the-bank-list)) |
| `POST /onboarding/fixed-expenses-estimate` | none, `estimateFixedExpenses` | 200, the estimate in whole kroner ([the fixed expenses estimate](#the-fixed-expenses-estimate)) |
| `POST /onboarding/calculate` | proof cookie, `onboardingCalculation` | 200, the figures, `persisted`, the goal kinds and `caseId` |
| `POST /onboarding/create-account` | proof cookie, `createAccount` | 202 `{ flowId }` |
| `POST /onboarding/confirm-account` | proof cookie, `confirmAccount` | 201 user + session |
| `GET /onboarding/result` | session | 200, the newest run's figures, or `null`, and the goal kinds |
| `POST /onboarding/economic-check` | proof cookie, `economicCheck` | 204 once the request is admitted |

The confirm carries the same proof as the step before it: the caller still has no session, and
the proof is what says the number behind this case was verified.

## The write window closes last

`platform.assert_onboarding_person_writable` allows an onboarding write only while
`platform.person.onboarding_completed_at` is null, so completing onboarding closes the window
(D127). Writes come first and the stamp comes last (D67): stamped first, the first write is
refused with `42501`, which a suite that mocks the repository cannot see, so
`OnboardingCreateAccountTests` runs against a real database. The stamp belongs to the confirm,
so a customer who never types the code keeps the window open and can walk the wizard again. The
same statement stamps `phone_confirmed_at`, the record that the funnel verified the number; no
guard reads it. The calculation step's person has not completed onboarding either, so the gate
admits its writes as it stands.

`create_calculator_run` is ungated on purpose, so a completed person can still store a run; it
follows the writes only for foreign-key validity, and `OnboardingWritableGateTests` pins that it
stays outside the gate.

## What a failure leaves behind

**`create-account` compensates nothing.** A refused write, a failed calculator run or a tenant
refusal leaves the person row and everything written onto it (D143). The calculation step
compensates nothing either: every calculation leaves an anonymous person, one that failed partway
included, and nothing reuses it. `UnclaimedCasePurge` deletes it 30 days after its
`claim_expires_at` (D192). The job runs in the API at start and then daily, and in one transaction
deletes every person with no login and no completed onboarding whose claim expired that long ago,
with its goals, runs and loans, the properties only it holds, and its household with that
household's placeholder members. Each deleted person's income rows go with it. The loans are
hard-deleted. A failed attempt logs a warning with its reason and is retried after 30 seconds, 1 minute
and 2 minutes. Once every attempt failed, the run raises the Sentry issue `Unclaimed case purge failed`,
checks in failed to the cron monitor `unclaimed-case-purge` and leaves the cases to the next day's run. A `create-account` signup has no `claim_expires_at`,
so the purge never reaches it: the cost there is an unclaimed person row per abandoned or refused
address, and that row keeps the address until someone submits onboarding for it again.
Since `person_email_unique_idx` (PLAT-427) made the address unique, that second submission
deletes the abandoned person and the case on it, then inserts a new person for the new
answers (PLAT-470). `create-account` looks the address up first, matched with `lower(email)`
as the index is:

| The address is on | `create-account` answers |
| ----------------- | ------------------------ |
| no row | a new person row, as before |
| a row with no login, no other household member with a login, no household invite and no completed onboarding — an abandoned signup — on the proved number | that row is deleted with its household and the placeholder members its `household` counts inserted, and a new person is created for the submission |
| an abandoned signup on another number | 400, `OnboardingMessages.EmailAlreadyInUse`; the row is not touched, since knowing an address is no claim to delete someone's case |
| a row with a login | 409, `AuthModuleMessages.AccountAlreadyExists` |
| any other row with no login — a live or dead invite placeholder, a linked member | 400, `OnboardingMessages.EmailAlreadyInUse`; the row is not touched |

The delete locks the row and judges it again with the same rules, so a row that gained a
login, a household member with a login or any invite row since the lookup is refused rather than
deleted. Placeholder members have no login, so they never stop the delete or the confirm.

**`confirm-account` compensates from the moment the account exists.** A failed link or stamp
detaches the person row and then deletes the account. The row keeps its property, loans, goals
and consents, so a compensated registration leaves an orphaned row with contact PII. That was
decided and shipped as is (D143), with the fix belonging to a GDPR erasure path. The name is
written over Graph only after the stamp, so no name is written onto an account about to be
deleted.

The compensation never throws, so the caller hears the original failure. It runs on no
cancellation token, because a caller who navigated away is one of the ways a registration fails,
and inheriting that cancellation would leave the orphaned account it exists to prevent. A
rollback or a detach that fails raises a Sentry Issue.

## The calculator run and the recall

`create-account` ends by running the [refinancing calculator](calculators.md) on the loans and
property it just wrote and throwing the answer away. The stored run is what
`GET /onboarding/result` serves. A case the calculator cannot take, such as one with no
estimated value, stores no run, and the result read then answers `null`. The run reads no loans of
its own, so there is no privileged read of `platform.loan` behind the funnel
([`loans.md`](loans.md)); `LoanInput.ToLoan` settles each loan's id before the write so the run
can name the rows. A refused persist is `persisted: false`, not a failed registration.

The loan's `interestRate` is defined as interest plus any contribution (bidrag), in percent. Nothing checks
that, and the web form labels the field "Rente (%)".
`save_onboarding_loans` soft-deletes every loan the person already had before it writes the
submitted set (`deleted_reason` `onboarding_resubmit`), and a resubmitted id is revived with its new values.

The recall runs in the caller's own scope and reads only runs stamped `onboarding`. It serves
the newest one's figures. `input` and `output` live on `calculator_audit` and are never read; the
response DTO's fixed shape is what keeps them off the wire. In the same scope it reads the kinds of
the person's live goals and answers them in `GoalKind` order, also where `result` is null.

## The calculation step

`POST /onboarding/calculate` runs the [refinancing calculator](calculators.md) on the case the
wizard has collected, after the OTP step and before any account exists, and stores it. It takes the
fields `POST /calculators/refinancing` takes
([the request](calculators.md#the-request-and-the-response)) without the top-level `zipCode`, plus:

| Field | Rule |
| --- | --- |
| `email` | the contact step's address, at most 100 characters, because the proof carries only the phone |
| `consents` | one to ten decisions, as `POST /onboarding/lead` takes them |
| `property` | the `EnrichedPropertyInput` that `create-account` takes, its `enrichmentData` capped at 32 768 serialized characters as there. Its `zipCode` is the postcode the step calculates with and queues for HubSpot, and a top-level `zipCode` is ignored. Its `squareMeters` is 0 to 9999 or null |
| `goals` | optional: the `GoalInput` list `create-account` takes, under the same rules ([goals](#goals)). Omitted, it is empty |
| `household` | the `HouseholdSizeInput` `create-account` takes: `adults` 1-2, the caller included, and `children` 0-10. Required here, since the web always sends it |
| `bank` | optional: a name exactly as `GET /onboarding/banks` returns it. One the stored list does not name is dropped ([the bank on the calculation](#the-bank-on-the-calculation)) |
| `fixedMonthlyExpenses` | optional: the household's fixed expenses in kroner a month, 0 to 1 000 000 with at most two decimals |
| `income` | optional, null as omitted: the `HouseholdIncomeInput`, whose optional `firstAdultGrossMonthlySalary` and `secondAdultGrossMonthlySalary` are each adult's gross salary in kroner a month, 0 to 10 000 000 with at most two decimals, the caller first. A second salary for a household of one adult is a 400 ([the salaries on the calculation](#the-salaries-on-the-calculation)) |

It answers the figures and loan counts the signed-in calculator answers, plus `goals`: the kinds it
was sent, in their order, `[]` when it was sent none, and never their free text.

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
login and no email, phone or name, because personal data waits for `create-account`. It writes the
property, the goals when there are any, and the loans through `OnboardingCaseService.WriteAsync`, as
`create-account` does, then provisions the person's household through `HouseholdService.CreateHouseholdAsync`,
the call `create-account` makes, with an empty placeholder member for each adult and child beyond the caller
([household](household.md#provisioning)). The same write puts the bank on the caller and the adult
placeholder, never on a child, the fixed expenses on the household, and each salary as an income row on its
adult. Last it stores the calculation it answers with as the person's
`onboarding` run, without calculating again ([calculators](calculators.md#what-is-stored)). It opens no
registration and records no consent. Each loan is stored under a new id whatever `id` the
client sent, since every calculation stores a new person and a reused id would name another person's
loan, which `save_onboarding_loans` refuses. The property is stored valued at `propertyValue` under `valueSource`, in
place of its own `estimatedValue`, so the case's valuation is the one its run took.

Each loan row also gets `monthly_payment`: what the calculation says the loan costs each month today, in whole
kroner, which for a `car`, `consumer`, `student` or `family` loan is the payment the customer stated. HubSpot gets
the same figure for the loan's slot, except a payment of 0, which the row stores as 0.00 and HubSpot is not sent.
The total stays in the run's `current_monthly_payment`. Each loan is rounded on its own, which moves the sum by up
to half a krone per loan, so with the 13 loans a case can hold the sum can be about 6 kr off the total.
`create-account` writes its loans before it calculates, so its home-loan rows have no payment and its other loans
store the payment as stated, and a resubmitted loan without one loses the payment it had. Nothing reads the column
yet (PLAT-795).

**`caseId` is the person's id** and a bearer key to the case. `platform.person.claim_expires_at` is set
to the expiry of the phone proof the request carried, at most `OtpPolicy.PhoneVerifiedTtl` ahead, so the
id stops being claimable within the hour. It is never written to a log line, an analytics event or an
exception message, and `PiiRedaction` filters a `caseId` key on the way to Sentry. Neither the onboarding
write failure line nor the household provisioning line (`HouseholdLogging.LogProvisionFailed`) carries
a person id, for the same reason.

**Failures.** A refused person or case write is a 500 `internal_error`, and what was written before
it is kept. A refused property, goal or loan write answers `OnboardingMessages.CaseWriteFailed`, on
this route and at `create-account`, and a refused household answers
`HouseholdMessages.CreateFailed`. The HubSpot write is queued before the store, so a failed store
does not lose it. A refused run store is `persisted: false`, with the case stored and its `caseId`
answered.

When `consents` grant `marketing_information`, it queues the property, `propertyValue`, the loans,
each with what it costs each month today, the figures it answers with, the goals, the
household's adults and children, and the bank, fixed expenses and salaries where sent, for HubSpot under `email` after the calculation ([HubSpot
upload](../shared/hubspot-upload.md)), with Raadtilbolig's facts for the slug in
`property.enrichmentData.slug`. It reads them from the enrichment cache, and fetches them again on a
miss, which can add up to Raadtilbolig's 10-second deadline. The response is the same either way,
and neither the port nor a failed fetch fails it.

The proof buys the right to spend the `onboardingCalculation` limit, counted per proved number, and
its expiry bounds the claim. A case the Director refuses is a 500 `internal_error` and a Sentry Issue,
as on the signed-in calculator.

## The bank list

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
accepted. The daily run is registered only where a database is, and does not run at start: dev and previews scale to zero, so
there the first request after 05:00 refreshes instead. HubSpot's read has 3 s, so a request that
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
daily run between attempts raises one only if its last attempt fails too. Without `HubSpot:AccessToken` every refresh fails, so a local run with an empty table answers 503.

### The bank on the calculation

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

### The salaries on the calculation

Each salary is rounded to whole kroner, ties up, and `NetSalary` in the `Calculator` project estimates
its net from that. The estimate is a port of the v4 calculator's, which stays the reference for the
figure, so both give the same figure. It applies 2026's Danish salary tax at Copenhagen's municipal rate, every
step rounded to whole kroner as a payslip rounds it. A test locks every step of a payslip example of 35 000 kr., which nets
23 439 kr. The example comes from the v4 calculator's net-salary test,
`shared/estimateNetMonthlySalary.test.ts` in the `finobo-laaneberegner-v4-azure` repo. Another test checks
the rates stay under SKAT's tax ceilings (skatteloft), since `NetSalary` applies none. When SKAT
publishes the next year's rates, the rates and ceilings in `NetSalary` and that example are replaced
together.

The pair is stored as one `platform.economy` row on its adult: the caller for the first salary and the
second adult's placeholder for the second. An adult without a salary gets no row. The same pair is
queued for HubSpot, so the store and the contact agree. A household of one has no second adult to hold
a salary, so a second salary sent with `adults: 1` is a 400 `bad_request` whose details name
`Income.SecondAdultGrossMonthlySalary`, the path the request's own field rules report under. A salary
of 0 is an answer and is stored and queued. A calculation without a salary leaves the contact's salary
as it was. A calculation for one adult likewise leaves an earlier second salary on the contact. The bound,
`PersonFieldRules.MaxIncomeMonthlyDkk`, is the one the person's income fields take, so a salary that passes here
can be stored there. Two decimals is what the database columns for salary and fixed expenses hold.

## The fixed expenses estimate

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
kind, and a kind sent twice is a 400. `create-account` stores the set through
`save_onboarding_goals`, which replaces whatever the person had. No response publishes the free
text, only the kinds. `POST /onboarding/calculate` takes the same `goals`, stores them through the
same function and echoes their kinds ([the calculation step](#the-calculation-step)). Under marketing
consent it also queues them, free text included, for HubSpot
([HubSpot upload](../shared/hubspot-upload.md)).

## Worth knowing

- Each of the four writes is one `SECURITY DEFINER` function in its own `service_role` scope, so
  a failure halfway leaves a partial case rather than rolling back. One outer transaction would buy little:
  the tenant call sits outside it anyway, and D143 already keeps a partial case.
- `P0002` from `save_contact_with_consents` means the person row is gone, and answers 404.
  Every other refusal is an `InternalErrorException`, whose message reaches the client.
- An optional value-type field (`id`, `refinancingDate`)
  accepts an explicit null here. A bare
  `int` would store 0 instead of NULL, which is worse.
- `RegisterContactInput` exists to publish `phone` as required; the OTP module's `ContactInput`
  leaves it optional.
- `create-account` takes an optional `household` of `adults` (1-2, the caller included) and
  `children` (0-10), the caps in `HouseholdFieldRules`. The household it provisions gets an
  empty placeholder row for each member beyond the caller ([household](household.md#provisioning)).
  Omitted, it is one adult and no children. With an `inviteToken` the counts go unused, since
  the invited person already has a household. `POST /onboarding/calculate` takes the same type,
  required there.
- `POST /onboarding/economic-check` stores nothing. Either answer sends two PostHog events:
  `onboarding_lead_submitted_full` with `accepted_economic_check`, since either completes the lead
  (D194), and `calculator_economic_check_accepted` or `_declined`; `false` is the declined check,
  not a 400. Both are keyed on the browser's PostHog id, which the web tier forwards as a header
  only with statistics consent, and without it nothing is captured (D193,
  [`analytics.md`](../shared/telemetry/analytics.md)). `email` is required because the proof
  carries only the phone. When the required `consents` grant `marketing_information`, by the rule
  `/onboarding/lead` uses, and `result` is present, the answer, yes or no, is queued for HubSpot
  under that email ([HubSpot upload](../shared/hubspot-upload.md)). `result` is the figure the
  caller was shown, and the browser leaves it out when the calculation failed: the events are
  still captured, and HubSpot gets nothing. Its fields are validated and never read. The response
  is 204 either way.
- `POST /onboarding/lead` is the contact step's lead, sent before the OTP step, so it has no
  credential and the rate limit is its only bound. It takes the OTP module's `ContactInput` and
  `Attribution` plus a `Visit` (cookie consents, page, user agent, PostHog id), and hands them to
  `IHubSpotUpload` with the client IP the rate limiter keys on. The default, `NullHubSpotUpload`,
  drops the lead until a real upload is registered. Every string has v4's cap
  (`LeadFieldLengths`), so a lead stays far below the 256 KB a Service Bus message holds, and one
  value over its cap refuses the whole lead. So the web cuts the user agent to 512 characters, as
  v4 did, and drops any other tracking value over its cap rather than cutting it. A lead without
  marketing consent never reaches the upload ([HubSpot upload](../shared/hubspot-upload.md)).
  The web sends the lead only with that consent, but the event does not read `consents`: the
  lead produces one PostHog event, `onboarding_lead_submitted_initial`, with `has_attribution`, true when a UTM parameter, a click id or `hutk` arrived. The tracking
  cookies, `npPartnershipAttr` and `landingPage` do not count, so the flag keeps its meaning. It
  fires here rather than on OTP verify so that PostHog and HubSpot count a lead at the same step.
  It is keyed on the browser's PostHog id, which the web tier forwards as a header only with
  statistics consent; without it nothing is captured (D193,
  [`analytics.md`](../shared/telemetry/analytics.md)).
