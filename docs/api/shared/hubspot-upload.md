# HubSpot upload

The temporary one-way push of onboarding leads into HubSpot. It lives in its own project,
`FinoboPlatform.HubSpotUpload`, which only the API references. It sits there so the stopgap
is deleted as one unit once a real sync replaces it, while `LayeringTests` keeps the upload from referencing
the API or ASP.NET Core. Infrastructure has since taken `Azure.Messaging.ServiceBus` for the permanent
[meeting invitations](../modules/meetings.md#the-invitation), and the dead-letter purge with it. The upload
puts each contact write on a Service Bus queue, and a processor in the same API writes each one to HubSpot.

```mermaid
flowchart LR
    Lead["POST /onboarding/lead"] -- "with marketing consent" --> Port["IHubSpotUpload"]
    Verify["POST /otp/verify"] -- "with marketing consent" --> Port
    Check["POST /onboarding/economic-check"] -- "with marketing consent and a shown figure" --> Port
    Calc["POST /onboarding/calculate"] -- "with marketing consent" --> Port
    Book["POST /meetings/book"] -- "after a 200, which needs marketing consent" --> Port
    Port -- "one message, 5 s timeout" --> Queue[("Service Bus queue<br/>one session per contact")]
    Port -. "send failed or timed out" .-> Sentry["Sentry issue<br/>and a log line"]
    Queue --> Processor["ServiceBusUploadProcessor"]
    Processor -- "a booked meeting's owner id" --> Consultants[("Postgres<br/>platform.finobo_consultant")]
    Processor -- "search, create or update, and log a booked meeting" --> HubSpot["HubSpot contacts<br/>and meetings"]
    Processor -. "no owner for a meeting, or gave up on a write" .-> Sentry
```

Each caller awaits the port, `POST /meetings/book` after its answer and the others before theirs, and the port never throws, so a contact write that cannot be queued is
reported and lost while the user's flow continues. The processor writes a booked meeting only with its consultant
as [owner](#the-owner), read from `platform.finobo_consultant`, and raises an issue when there is none. The daily
[consultant sync](../modules/meetings.md#the-consultant-table) fills that table, HubSpot owner ids included.

A lead claims consent through `hs_legal_basis` and `hs_marketable_status`, and any write for an unknown
email creates the contact, so the lead, OTP, economic-check and calculation endpoints hand the port a write
only when the request's consents grant `marketing_information` and refuse it nowhere
(`ContactConsentInput.HasMarketingConsent`). Through `MarketingConsentGate`, each drops any other write with
one Information line that carries no identifiers, and answers as it would have. `POST /meetings/book` refuses
instead: without marketing consent it answers `400 bad_request` and books nothing (René, 2026-10-26).

## Registration

`Core/HubSpotUpload/Interfaces/IHubSpotUpload` has `SubmitLeadAsync`, `RecordVerifiedPhoneAsync`,
`RecordEconomicCheckAsync`, `RecordCalculationAsync` and `RecordSelfBookingAsync`. The onboarding, OTP
and meetings modules each register `NullHubSpotUpload`, which drops every write, with `TryAdd`. `AddHubSpotUpload` registers
`ServiceBusHubSpotUpload`, also with `TryAdd`, the processor that receives the queue, and the
[purge](#purging-dead-letters) of its dead letters. It registers them only when both hold:

- `HubSpotUpload:ServiceBusNamespace` and `HubSpotUpload:QueueName` are both set;
- `AddPlatformHubSpot` returned `true`, so the real transport has an access token. Without one nothing
  can reach HubSpot, and queuing would carry contacts through Service Bus for nothing. Prod is in that
  state until its portal exists.

Otherwise it registers nothing and the null stays. That covers local runs, tests and the host
`dotnet build` starts, which have no Service Bus, so none of them starts a receiver. A preview has its
own queue, so it runs the whole upload against the sandbox. `Program.cs` calls it before
`AddOtpModule`, `AddOnboardingModule` and `AddMeetingsModule`, so its `TryAdd` is
the one that lands. A namespace the Service Bus client would refuse fails the start, rather than every request that
queues a write, and so does a missing `HubSpotUpload:MaxDeliveryCount`.

Where both Graph keys, `Meetings:Graph:ManagedIdentityClientId` and `Meetings:Graph:ConsultantGroupId`, are set too,
it also registers the [consultant sync](../modules/meetings.md#the-consultant-table), which shares the upload's call
budget.

The processor also needs the platform connection string, since a booked meeting's [owner](#the-owner) is kept in
`platform.finobo_consultant`. `AddHubSpotUpload` does not check for it, and every deployed environment has one.
Without it the handler cannot be built, so every message fails, a lead's too: each delivery raises "HubSpot upload
processor failed" as a bug in the handler would, and the unsettled message comes back until the broker dead-letters
it after its last delivery.

## The mapping

`LeadWrite` builds the contact properties in the request. A blank value is left out, so a write never
empties a field the contact already holds.

| Property | Value |
| -------- | ----- |
| `firstname`, `lastname` | trimmed |
| `country` | `Danmark` |
| `phone` | `+45 12 34 56 78`, left out without a number |
| `konverteringspunkt__c` | `Platform_Onboarding` |
| `quiz_navn__c` | `Platform Onboarding` |
| `dato_for_seneste_marketing_h_ndelse__c` | the day's midnight UTC in epoch milliseconds |
| `hs_legal_basis` | `Freely given consent from contact` |
| `hs_marketable_status` | `true`, kept by decision; HubSpot ignores it, measured 2026-10-15 |

`VerifiedPhoneWrite` builds the write `POST /otp/verify` queues: `phone`, spaced the same way, from the OTP
challenge, and `konverteringspunkt__c` = `Platform_Onboarding`, nothing else.

`EconomicCheckWrite` builds the write `POST /onboarding/economic-check` queues:
`resultat__ja_nej_til_okonomitjek_2` = `Ja` or `Nej`; on a no `konverteringspunkt__c` = `Platform_Onboarding`, so
the portal's workflow sets the lead type; on a yes `leadtype__c` = `Diamant` and `konverteringspunkt__c` =
`Diamant: Platform_Onboarding`, as v4 writes `Diamant: Omlægningsberegner_v5` there. The change of value is what
enrolls the lead in the portal's Diamant workflow: HubSpot's "property value changed" trigger does not run on a
value written again.
`auto_ai_svar__c` is never sent: by decision the AI text was for the audit only, and the calculator no longer
writes any (C30).

`SelfBookingWrite` builds the write `POST /meetings/book` queues after either 200, `booked` or
`already_booked`: `leadtype__c` = `Diamant` and `konverteringspunkt__c` = `Diamant: Selvbook` on the contact.
Prod's workflows match on that text. A later write may overwrite it with `Platform_Onboarding`, by decision
(René, 2026-10-21): a calculation run after the booking does.

A `booked` answer's write also carries the meeting where Graph booked it, keyed on the Graph event id, which the
processor [logs in HubSpot](#receiving), and the consultant's Entra object id, by which it reads the meeting's
[owner](#the-owner). A stub booking has no event id, so its write carries neither. Nor does an
`already_booked` answer's: the request that booked the meeting logged it, and the answer has no event id. The
meeting has no body, and its title leaves out the customer's name, since the contact already holds the name and the
phone.

| Meeting property | Value |
| ---------------- | ----- |
| `hs_unique_id` | the Graph event id, set by the upsert rather than among the properties |
| `hs_timestamp`, `hs_meeting_start_time` | the start in UTC, as `2026-11-05T09:00:00Z`. HubSpot refuses a meeting without `hs_timestamp` |
| `hs_meeting_end_time` | the end, half an hour later |
| `hs_meeting_title` | `Økonomitjek med Finobo` |
| `hs_meeting_outcome` | `SCHEDULED` |
| `hs_activity_type` | `Møde`, the portal's own option, which its self-booked meetings carry |
| `hubspot_owner_id` | the consultant's HubSpot owner id, added by the processor |

A write that carries a meeting also sets `platform_selvbook_booket_tidspunkt` on the contact to the time it was
queued, in epoch milliseconds: when the customer booked, not when the meeting starts. The portal's self-booking
workflows start when it changes, and a redelivery writes the same value, so they start once per booking.

`CalculationWrite` builds the write `POST /onboarding/calculate` queues after it calculates, one per
calculation, so the latest wins. A missing value is left out like a blank, and so is a 0 except in a rate, since
0 % is a real rate, in a term, where 0 years is a stated payment that repays the loan in under half a year, in the
payment a `car`, `consumer`, `student` or `family` loan must state, in the savings and the debt reduction, where 0 is
a real answer, and in the children count, where 0 is an option of its own. Numbers are invariant,
without trailing zeros. A rate goes as a fraction, 4.5 % as `0.045`, since both portals give the rate properties
HubSpot's `percentage` display hint (prod since 2026-10-22, the sandbox since 2026-11-02). An option is written as
its value, never its label, as the sandbox defines it (read 2026-10-20): one HubSpot does not define makes it
refuse the whole write. The portal has three mortgage slots and two for every other kind, which the request's
limits in `LoanFieldRules` keep a calculation within. A `realkredit`, `car`, `consumer`, `student` or `family`
loan's slot is its place among the loans of its kind. The first `banklaan` fills the `boliglan_*` properties and
the second the `banklan_1_*` ones. A count is left out below 1: the request cannot tell a customer who chose 0 from
one who was not asked, so a count select's `0` option is never sent. Prod is the reference for the loan count and
slot names (read 2026-11-02). A left-out property keeps what the contact already holds (René, 2026-11-02), so a
later calculation with fewer loans of a kind leaves the slots above them as they were, and one with none of a kind,
or a single `banklaan`, leaves that count as it was.

| Property | Value |
| -------- | ----- |
| `address`, `city` | the request's `property`, trimmed |
| `zip` | its postcode as text |
| `company` | `{address}, {zip} {city}`, left out without an address |
| `auto_boligtype__c`, `kunde_boligtype__c` | its Danish property type, both the same, since the request carries one |
| `auto_kvm_bolig__c`, `kunde_kvm_bolig__c` | its square metres, both the same |
| `kunde_boligv_rdi__c`, `resultat_bolig_vardi__c` | the request's `propertyValue` |
| `boligv_rdi__c`, `boligv_rdi_ekstern__c` | the public valuation, or else the request's `propertyValue` |
| `auto_seneste_vurderingsbel_b__c` | the public valuation |
| `auto_seneste_vurderingsdato__c`, `auto_opf_rsels_r__c` | the valuation year and the construction year, as 1 January at midnight UTC in epoch milliseconds |
| `auto_senest_handel__c` | the last purchase date, at midnight UTC in epoch milliseconds |
| `boligg_ld_ekstern__c`, `kunde_restg_ld__c` | the sum of every loan's `remainingDebt` |
| `friv_rdi_ekstern__c`, `friv_rdi_bolig_1` | the free equity the calculation answered with |
| `m_nedlig_besparelse_ekstern__c`, `arlig_besparelse_ekstern` | its monthly and yearly savings |
| `resultat__potentiel_nedsk_ring_i_restg_l_2` | its debt reduction |
| `realkreditl_n_type_ekstern__c`, `auto_rentetype__c`, `kunde_rentetype__c` | the primary loan's `rateType`: `Fast` or `Variabel`, left out without one |
| `realkreditl_n_rente_ekstern__c`, `kunde_rentesats__c` | the primary loan's `interestRate`, as a fraction |
| `realkreditl_n_l_betid_r_ekstern__c`, `kunde_l_betid__c` | the primary loan's `remainingTermYears`, or for another kind the term derived from its stated payment, left out where that payment never repays it |
| `antal_g_ld_i_realkredit_bolig_1` | the number of `realkredit` loans, left out without one |
| `g_ld_i_realkredit_{n}`, `realkredit_rente_bolig_1__lan_{n}`, `realkredit_lbetid_bolig_1_lan_{n}` | mortgage `n`'s debt, rate as a fraction, and term, where `n` is its place among the `realkredit` loans |
| `realkredit_ydelse__pr_mdr__bolig_1__lan_{n}` | what it costs each month today, from the engine, in whole kroner |
| `realkredit_med_uden_afdrag__bolig_1__lan_{n}` | `Uden afdrag` for `afdragsfri` and `Med afdrag` for `afdrag`, from the `repayment` the request always carries |
| `realkredit_lanetype_lan_{n}_bolig_1` | `Fastforrentet` (the option labelled Fast) for `fast` and `Variabel` for `variabel`, from the `rateType` the request always carries |
| `realkredit_variabel_rente_bolig_1__lan_{n}` | `F-kort`, `F1`, `F3`, `F5` or `Rentemax` for the subtype of that name, otherwise `Andet` |
| `realkredit_anden_variabel_rente_type_bolig_1__lan_{n}`, `anden_lanetype_bolig_1__lan_{n}` | the caller's own words, or else a subtype with no option of its own, such as `F2` |
| `refinansieringsdato_bolig_1__lan_{n}` | the refinancing date at midnight UTC in epoch milliseconds |
| `note_til_realkreditlan` | the note of the last mortgage that has one |
| `g_ld_i_boliglan` | `Ja` with a `banklaan`, otherwise `Nej` |
| `boliglan_storrelse`, `boliglan_rente`, `boliglan_lbetid`, `boliglan_ydelse__pr_mdr_`, `boliglan_meduden_afdrag`, `note_til_boliglan` | the first `banklaan`, as a mortgage, so the rate is a fraction |
| `boliglan_lanetype` | the same options as a mortgage's, from the `rateType` the request always carries |
| `banklan_1_storrelse`, `banklan_1_rente`, `banklan_1_ydelse__pr_mdr_` | the second `banklaan`'s debt, rate as a fraction, and monthly payment |
| `antal_banklan` | the number of `banklaan` loans after the first, which is the boliglån, so it is left out with fewer than two |
| `antal_billan`, `antal_forbrugslan`, `antal_sulan`, `antal_tillgslan__familielan` | the number of `car`, `consumer`, `student` and `family` loans, left out without one |
| `beregner_{kind}_{n}_storrelse`, `beregner_{kind}_{n}_rente`, `beregner_{kind}_{n}_ydelse__pr_mdr_` | loan `n` of that kind's debt, rate as a fraction, and the monthly payment the customer stated, in whole kroner and 0 included, where `{kind}` is `billan` for `car`, `forbrugslan` for `consumer`, `su_lan` for `student` and `tillaegslan` for `family` |
| `boliglan_brugt_til`, `boliglan_brugt_til__andet` | never sent: a loan states no purpose, so there is no source (René, 2026-10-20) |
| `formal_kategorier` | the request's `goals`, `;`-joined: `renovation` is `Renovere bolig`, `investing` `Opsparing og investering`, `room` `Få mere luft i økonomien`, `purchase` `Større køb, fx en bil`, `overview` `Overblik over min økonomi` and `move` `Flytte eller købe bolig`. `other` adds nothing, since the property has no `Andet` |
| `beregner_formaal_med_forloebet` | the `other` goal's `freeText`, trimmed |
| `beregner_personer_i_husstanden` | the request's `household.adults`, `1` or `2` |
| `beregner_personer_i_husstanden_born` | its `household.children`, `0` to `10`, `0` included |
| `beregner_voksen_1_nuvaerende_bank` | the HubSpot option value of the request's `bank`, never its label: `SJF Bank` is sent as `Sparekassen Sjælland-Fyn`. Left out without `bank`, when the stored list does not name it, or when the list cannot be read |
| `beregner_voksen_1_lon_for_skat`, `beregner_voksen_1_lon_efter_skat` | the request's `income.firstAdultGrossMonthlySalary` in whole kroner and its estimated net, `0` included ([the salaries](../modules/onboarding.md#the-salaries-on-the-calculation)). Left out without it |
| `beregner_voksen_2_lon_for_skat`, `beregner_voksen_2_lon_efter_skat` | the same for `income.secondAdultGrossMonthlySalary`. Left out without it |
| `beregner_indbetaler_til_faste_udgifter` | the request's `fixedMonthlyExpenses`, a number in kroner with at most two decimals, as `platform.household` stores it, `0` included. Left out without it |
| `konverteringspunkt__c` | `Platform_Onboarding` |

The primary loan is the first `realkredit` loan, or the first loan when there is none, since those properties
describe a mortgage. The figures are whole kroner, the calculation's, as the response carries them.

The goal properties follow the missing-value rule above, and a left-out property keeps what the contact already
holds. `formal_kategorier` is left out without goals or when `other` is the only one, and
`beregner_formaal_med_forloebet` when no goal is `other`. A contact who calculates again can therefore show
categories from one calculation and text from another. René chose this on 2026-10-30. It keeps the text
Omlægningsberegner_v5 writes to the same property. The upload writes both properties to the contact only, and a
portal workflow copies them to the deal (René, 2026-10-30). Each `formal_kategorier` option's value is its label
on both portals (read 2026-10-30).

The two household properties are selects whose option values are exactly `1`-`2` and `0`-`10` on both portals
(read 2026-11-02), the ranges the request enforces through `HouseholdFieldRules`. Raising a cap there without
adding the option in HubSpot would make HubSpot refuse the whole write.

A `bank` is checked against the stored copy of the bank list, which is refreshed once a day. A failed refresh
keeps the copy, so it is as old as the last successful refresh, with no upper bound. An option deleted in HubSpot
after that refresh therefore passes validation, HubSpot refuses the whole contact write with `INVALID_OPTION`, and
the message is dead-lettered with all its properties. The Sentry issue "HubSpot upload gave up on a write" carries
the operation, status `400` and `VALIDATION_ERROR` but never the property name, so it does not show that the bank
caused it.

The public valuation and the three dates are Raadtilbolig's facts, which the request never carries. The
endpoint looks them up by the slug the request echoes in `property.enrichmentData.slug`, through the
[address module's cache](../modules/address.md#the-cache), and a miss fetches them again. The lookup has
Raadtilbolig's own deadline, `Raadtilbolig:TotalTimeout`, and not the request's token, so a caller who aborts
does not lose the write. Whatever the lookup finds, the write is queued, and facts that are missing or hold no
public valuation log [one warning](#the-incomplete-facts-warning). Raadtilbolig has nothing for
`auto_ndrings_r__c`, `auto_by_landzone__c`, `auto_gns_m2_pris_i_omr_det__c`, `auto_energim_rkning__c` or
`auto_cvr_pa_adressen__c`, so they are never sent.

### The incomplete-facts warning

A calculation queued without the facts, or with facts that hold no public valuation, logs one `Warning`, event 80
of `OnboardingEndpoints`: `Calculation queued for HubSpot with incomplete property facts {Reason} {PropertyType}`.
Each field takes only the values below, so a log query or a dashboard can group by them, and neither carries the
address or the slug.

| `Reason` | When | The write carries |
| --- | --- | --- |
| `no_address` | the request echoes no slug, or one enrich refuses as blank or malformed, which the web never sends | no facts |
| `not_in_raadtilbolig` | Raadtilbolig has no such property: a 404, or `property: null` on any link status but `unresolved` | no facts |
| `unresolved` | `property: null` on an `unresolved` link, the answer an andelsbolig gets | no facts |
| `raadtilbolig_failed` | the lookup failed inside the provider: its own timeout, a 5xx or 4xx, a body that is not JSON or has changed shape, or no configuration | no facts |
| `timeout` | the endpoint's own deadline ended the lookup | no facts |
| `missing_valuation` | Raadtilbolig has the property, cached or fresh, but no public valuation above 0, the rule `auto_seneste_vurderingsbel_b__c` is sent by, as for a plot or a new build | the other facts |

`PropertyType` is Raadtilbolig's raw `property_type`, such as `housing_cooperative` or `plot`, where it is a type
this build knows (`Raadtilbolig/Mapping/PropertyTypes.cs`). For `missing_valuation` it is the property's own, read
from the provenance the cache keeps beside it. For `unresolved` and `not_in_raadtilbolig` it is the type the
answer's [`property_candidates`](../reference/raadtilbolig.md#why-v3-and-what-its-answers-mean) share, and `mixed`
where they name more than one known type. It is `unknown` where there is no known type to name: none was sent, or
one this build does not know, as on a 404 and on every `no_address`, `timeout` and `raadtilbolig_failed` line.

Where the slug reads as no address, enrich has no picked address to stand in either and throws, and the line names
the cause behind it: `not_in_raadtilbolig` for any miss, an unresolved one included, and `raadtilbolig_failed` for
a failure.

### Attribution and the visit, under cookie consent

The browser should only send a cookie the visitor consented to, but the server gates again on the two
consents in the lead's `visit`, so a browser that sends too much still cannot put an identifier into
HubSpot. A lead without a `visit` counts as no consent. A gated property is left out of the write rather
than emptied, so a value an earlier consented visit left on the contact stays.

| Consent | Properties |
| ------- | ---------- |
| none | `utm_source__c`, `utm_medium__c`, `utm_campaign__c`, `utm_content__c`, `landing_page`; with a visit also `page_location`, `cookie_consent_marketing` and `cookie_consent_statistics` (`true` or `false`) |
| statistics | `ga`, `ga_session`, `posthog_distinct_id` |
| marketing | `gclid` and `gclid__c` (the same value), `fbclid`, `ttclid`, `fbp`, `fbc`, `gcl_au`, `ttp`, `li_fat_id`, `np_partnership_attr`, `hubspot_user_token`, `client_ip_address`, `client_user_agent` |

- **The UTM fields go without consent** because they are campaign data, not identifiers. `utm_term`
  is never sent.
- **Page URLs** (`landing_page`, `page_location`) are sent only as absolute http or https URLs. Without
  marketing consent they keep only the scheme, host, path and `utm_*` query parameters, because any
  other parameter can carry a click id. With marketing but not statistics consent they lose only Google's
  `_gl` parameter, which carries the analytics cookies across domains.
- **The tracking ids** `gclid`, `fbclid`, `ttclid`, `ga`, `ga_session`, `fbp`, `fbc`, `gcl_au`, `ttp`,
  `li_fat_id` and `np_partnership_attr` are dropped when they are the literal text `undefined` or
  `null`, which an unfilled ad URL template or a stringified `undefined` leaves behind.
- **The UTM fields, the three click ids and `hubspot_user_token`** lose control characters, HTML tags,
  `javascript:`, `on…=` event handlers and zero-width characters, in that order.
- **First touch** keeps a value the contact already holds for `ga`, `ga_session`, `fbp`, `fbc`,
  `gcl_au`, `ttp`, `li_fat_id`, `np_partnership_attr`, `gclid`, `gclid__c`, `fbclid`, `ttclid`,
  `landing_page` and the [owner](#the-owner), `hubspot_owner_id`. The receiving side's search reads those
  fourteen, and an update leaves out each one the contact holds a non-blank value for. A create sends them all, and an update always overwrites
  the UTM fields and `konverteringspunkt__c`.

## Sending

Each write is one message whose JSON body holds the trimmed, lowercased `email`, the `properties`, and the
`meeting` with its `calendarEventId`, `properties` and `consultantId`, which is null on every write but a new
booking's.

- **`SessionId`** is SHA-256 of that email in hex, so a contact's writes are handled one at a time and
  in order. It is guessable from a list of emails, so it is never logged.
- **`MessageId`** is a GUID minted once per write. The SDK's own retries resend it and the queue's
  10-minute duplicate detection drops the copy, while a second write for the same contact keeps its own.
- **The send timeout** is 5 seconds, never the request's token: the port takes none, so an aborted request
  cannot cancel a contact write it already submitted. The SDK ignores the timeout's token while it opens its
  connection, so `ServiceBusHubSpotUpload` stops waiting at 5 seconds itself.

Any failure is logged as a warning and raised as the Sentry issue "HubSpot upload may not have queued
a contact write", through `IIssueReporter`. Both carry only the reason (the Service Bus failure reason, or else
the exception's type) and the message id, and the issue for a self-booking also the booking's id, since the message id
is random. "May", because a send that timed out can still have landed. There is no outbox.

## Receiving

`ServiceBusUploadProcessor` is a hosted service in the API. It receives the queue with a
`ServiceBusSessionProcessor`: up to 16 contacts at once and one message at a time within a contact, so a
contact's writes reach HubSpot in the order they were queued. A session idle for 10 seconds frees its
slot.

For each message, `ServiceBusSettlement` reads the body back through `ContactWriteMessage`, the one place
the format is written and read. `ContactWriteHandler` then writes the contact, and a new booking's meeting,
through the [HubSpot transport](hubspot.md):

1. A meeting: the consultant's [owner](#the-owner), from the table. Without one, nothing is written.
2. `contacts.search` for the email, at most one result.
3. No contact: `contacts.create` with the write's properties and the owner, `email`, and `lifecyclestage` set to
   `subscriber` (Ny).
4. A meeting: `meetings.upsert` to `crm/v3/objects/meetings/batch/upsert` with `idProperty` = `hs_unique_id`,
   the event id and the owner, then `meetings.associate`, a `PUT` with no body to
   `crm/v4/objects/meetings/{id}/associations/default/contacts/{id}`, HubSpot's own meeting-to-contact type.
5. A contact found in step 2: `contacts.update` of its id with the write's properties, and the owner where the
   contact has none. The lifecycle stage is left out, so an update never moves a contact back to Ny.

The meeting exists before the update writes `platform_selvbook_booket_tidspunkt`, which starts the portal's
self-booking workflows, and the contact's owner arrives in the same update. A contact the write creates gets the
conversion point, the booking time and the owner in step 3, before the meeting exists, so its workflows can start
without the meeting. That is rare, since the lead's write has normally created the contact.

A redelivered write finds the meeting it made, because the upsert is keyed on the event id and a repeated
association changes nothing. A plain create would not do: HubSpot refuses a second meeting with the same
`hs_unique_id` with a 400, which would dead-letter the write and the contact's properties with it. The upsert
cannot carry the association either, since HubSpot drops an upsert's `associations` silently. Every redelivery
upserts the meeting again, its owner included, so an edit made in HubSpot between deliveries, to the outcome,
title, times or owner, is overwritten within the retry window.

A write with a meeting costs one search and three calls whichever way it goes, any other write one search and one
call. Each call, and each of the consultant sync's owner lookups, first waits for a permit from `HubSpotCallBudget`: 4 searches and 15 calls a second, under the account's 5 searches a second
and 190 calls per 10 seconds. A call over the budget waits in an unbounded line, oldest first. The permit is taken just before its call, so a contact
waiting between deliveries holds none. The budget is per replica, so it holds only while the API runs
one replica (PLAT-617); every further replica adds a whole budget.

A write HubSpot accepted completes the message. A failure is one of two kinds:

- **Rejected:** an HTTP 400, which no later delivery can fix, a body that holds no write, a meeting call
  that answered 2xx without a result, as a batch can for an input it refused, or a meeting whose consultant
  has no [owner](#the-owner) to write it with. The dead letter then carries the refused input's error category,
  where it has HubSpot's shape.
- **Transient:** everything else, because it can clear: a 409 when search lag made a create meet the
  contact it missed, a 429, a 5xx, a timeout, a 401 or 403 on a write, and a portal-guard refusal.

A transient failure waits under the session lock, then abandons the message, which comes straight back as
its next delivery. The waits double from one minute: 1, 2, 4, 8 and 16 minutes before deliveries 2 to 6,
about 31 minutes in all. Rescheduling instead would let the contact's later writes overtake it. The
processor renews a session's lock for that total plus 30 minutes. Both the waits and the renewal come from
`Infrastructure/ServiceBus/Redelivery`, which the [meeting invitations](../modules/meetings.md#the-invitation)
use too. Renewal runs per session, so a later
write in a long-held session can outlive it, and comes back with one more delivery.

A rejected write, or a transient failure on the queue's last delivery, is dead-lettered at once. The reason
is `rejected` or `retries-exhausted`, and the description holds the operation, status and category. It
then raises the Sentry issue "HubSpot upload gave up on a write", which also carries the message id and the
delivery count. The dead-letter alert sees the message too, where
[alerts are enabled](../../../bicep/README.md#which-environments-alert).

A stopping processor or a lost session lock cancels the write mid-call or mid-wait. The SDK cancels the
handler's token only on a stop, so the settlement also listens for the lock-lost event. Either is logged at
Information and raises nothing, because the unsettled message comes back with one more delivery; after the
last delivery the broker dead-letters it, and only the alert fires, where
[it is enabled](../../../bicep/README.md#which-environments-alert). Any other cancellation reaches the
processor's error handler.

Each settlement logs one line with the operation, HubSpot's status and error category, the message id and
the delivery count, never the email, the properties or the session id. A processor error logs only its
source and the Service Bus reason. It raises the issue "HubSpot upload processor failed" only when a person
must clear it: a missing identity or role, a missing or disabled queue, or a bug in the handler. The SDK recovers from the rest.

## The owner

The meeting's owner is always its consultant, and the contact's owner is set only where the contact has none, as
HubSpot's scheduler did on a first booking. The portal's self-booking workflow copies the contact's owner to the
contact's and the deal's `kundekonsulent`, and without an owner its workflows do not move the deal. So a write that
carries a meeting gets its owner before any HubSpot write, and without one nothing of it is written.

`ConsultantOwnerLookup` reads the owner id from the consultant's row in `platform.finobo_consultant`, by the
write's consultant id, and asks HubSpot nothing. The daily [consultant sync](../modules/meetings.md#the-consultant-table)
fills the id from HubSpot's owners by the consultant's mail and clears it when the mail changes by more than its
case, so the row answers for the consultant's current mail.

Without an owner the processor writes nothing to HubSpot, raises an issue at once with a warning line beside it, and
settles the message by the cause:

| Case | Issue | Carries | Settled as |
| ---- | ----- | ------- | ---------- |
| The meeting's write lacks the consultant's id | "A booked meeting's write names no consultant to own it, so it is not written" | nothing | rejected, as `message.read` |
| The consultant has no row, or a row without an owner id | "A customer consultant has no HubSpot owner id in the consultant table, so their meeting is not written" | the consultant's Entra object id | rejected, as `consultants.owner` |
| The table cannot be read | "A customer consultant's HubSpot owner could not be read, so the meeting is not written yet" | the exception type | transient, as `consultants.read` |

A missing owner id is rejected rather than retried, since the sync fills it once a day, after the write's last
delivery. Either dead letter also raises "HubSpot upload gave up on a write". A consultant without an owner id is not
[offered or booked](../modules/meetings.md#the-consultants-dates), so a missing one was cleared after the booking, by
a new mail or by hand. The next run fills it again where HubSpot has an owner with the consultant's mail, but those
already dead-lettered do not come back, and no one can re-send a dead letter in prod, since no person holds the
Service Bus Data Sender role there yet, so whoever takes the "no HubSpot owner id" issue enters those meetings in
HubSpot by hand, makes the consultant the contact's owner where it has none, and only then sets
`platform_selvbook_booket_tidspunkt` on the contact. That starts the self-booking workflows, which move the deal only
with an owner; without the field the booking gets no deal and no confirmation mail.

A write HubSpot refuses with the owner on it, such as `400 INVALID_OWNER_ID` for an owner id it no longer knows, is
rejected like any other 400: sent once and dead-lettered. The row keeps that id, since the sync looks up only a row
without one; clearing it by SQL makes the next run look it up again.

A known limit: once a meeting's write is dead-lettered for want of an owner, a later `already_booked` write for the
same customer carries no meeting, so it skips the owner step and sets `konverteringspunkt__c` on a contact that may
have no owner. The dead-lettered write's issue has already fired by then.

## Purging dead letters

Service Bus never expires a dead letter, and each one carries a contact, so `DeadLetterPurge`, a hosted
service in `Infrastructure/ServiceBus`, deletes them after 30 days. The upload and the
[meeting invitations](../modules/meetings.md#the-invitation) each register their queue as a `PurgeTarget`, and
the one purge empties each on its own, at the same time, so one queue's failure or retries hold up no other. It
runs when the API starts, because a replica may not live a whole day, and then once a day.

Each run receives the dead-letter queue in peek-lock, in queue order. It completes every message enqueued
more than 30 days ago, which deletes it, and ends at the first younger one, which it abandons so the lock
frees at once.

- **No session receiver.** The dead-letter queue is not a session queue: it holds the messages Service Bus
  dead-letters for having no session id, and the SDK's session receiver cannot target a sub-queue.
- **The age is `EnqueuedTime`.** The SDK exposes no dead-letter time, and the enqueued time is never later,
  so the purge errs towards deleting. Whether a dead letter's `EnqueuedTime` is its first enqueue or its move
  to the dead-letter queue is unverified. If it is the first, a message dead-lettered after a younger one
  waits behind it, by at most the queue's 7-day time-to-live.
- **Not batch delete.** The SDK's `DeleteMessagesAsync` and `PurgeMessagesAsync` are internal in
  `Azure.Messaging.ServiceBus` 7.21.0.
- **A failed attempt** logs a warning with its Service Bus reason and is retried after 30 seconds, 1 minute and
  2 minutes. A queue that fails every attempt fails the run, which checks in failed to the cron monitor
  `dead-letter-purge` ([the alerts](telemetry/sentry/alerts.md)), and the next run tries again. It raises no issue:
  a missing role or queue stops the processor as well, which raises "HubSpot upload processor failed", and
  a role cannot be granted on a sub-queue alone.

Each run logs one line per queue with the count and the queue's name, never a message id or anything from a
message.

## Configuration

| Setting | Meaning |
| ------- | ------- |
| `HubSpotUpload__ServiceBusNamespace` | the fully qualified namespace; set by `bicep/api.bicep` |
| `HubSpotUpload__QueueName` | the session queue, a preview's own; set by `bicep/api.bicep` |
| `HubSpotUpload__MaxDeliveryCount` | the queue's `maxDeliveryCount`, the delivery the processor dead-letters on; `bicep/api.bicep` passes on the queue's own |

The client signs in with the host's `DefaultAzureCredential`, the container's managed identity in
Azure, and needs Azure Service Bus Data Sender and Data Receiver. Data Receiver covers the purge's
dead-letter queue too, by Microsoft's role definition (`Microsoft.ServiceBus/*/receive/action`) rather
than a live run so far. There is no connection string.
