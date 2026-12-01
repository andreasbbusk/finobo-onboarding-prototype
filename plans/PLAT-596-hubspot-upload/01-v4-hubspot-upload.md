# PLAT-596 HubSpot-Upload: hvad v4 sender til HubSpot

Kilde: `Finobo-Group-ApS/finobo-laaneberegner-v4-azure`, `main` på commit
`ddb4a3372bc9bbc0516acb11bfb2df963a1e2314` (merge af PR #131 `beta` → `main`, 2026-10-12). Den
commit indeholder PR #126 (merge `33b65cf`), PR #127 og PR #129 (merge `e19f52c`). Alle stier er
relative til v4-repoet, og linjenumre er fra den commit, medmindre en sti starter med
`docs/hubspotSync/` (så er det dette monorepo). Repoet er kun læst. Der er ikke kaldt noget
HubSpot-API.

## Kort fortalt

- v4 skriver kun til **contact**-objektet (search → create eller PATCH) og booker møder via
  **Scheduler API'et**. v4 opretter ingen deals, notes, files eller associations selv. Deal,
  lifecycle-skift og owner kommer fra portalens egne workflows, der reagerer på
  `konverteringspunkt__c`.
- Identitet er udelukkende e-mail (lowercased). Hvert eneste skrivekald laver sin egen search
  først. Der gemmes intet HubSpot-id til genbrug.
- Den samme kontakt skrives op til fire gange pr. gennemløb: initial lead (step 3a), telefon efter
  OTP, Selvbook efter booking og Diamant/Nej i step 4.
- Beta skriver til **produktions-HubSpot** med produktionens token. Siden PR #129 (2026-10-12) er
  der ingen test-gating, og beta-leads udløser de samme sGTM-/PostHog-workflows som prod.
- Fejl kaster ikke mod brugeren. De logges, lægges i `failed_leads` og gensendes af en cron.
  Der er ingen outbox; HubSpot-kaldet sker synkront i requesten.

## 1. Alle HubSpot-kald

Base-URL er hardcodet `https://api.hubapi.com` (`server/features/hubspot/hubspotApiBase.ts:1`,
`server/features/meetings/hubspotSchedulerClient.ts:18`). Auth er altid
`Authorization: Bearer ${HUBSPOT_ACCESS_TOKEN}`.

### Runtime (appen selv)

| # | Endpoint | Metode | Objekt | Art | Kode |
|---|---|---|---|---|---|
| 1 | `/crm/v3/objects/contacts/search` | POST | contact | **læs** (dedup før hver skrivning): `email EQ <lowercased>`, `limit: 1`, properties = first-touch-nøglerne + `firstname`, `email` | `hubspot/hubspotContactsClient.ts:37-57` |
| 2 | `/crm/v3/objects/contacts` | POST | contact | create (når #1 ikke fandt noget) | `hubspot/hubspotContactsClient.ts:60-73` |
| 3 | `/crm/v3/objects/contacts/{id}` | PATCH | contact | update (når #1 fandt et id) | `hubspot/hubspotContactsClient.ts:60-73` |
| 4 | `/events/v3/send` | POST | custom event `pe310519663_calculator_form_submit` | create, fire-and-forget efter succesfuld #2/#3 når `hubspot_user_token` og e-mail findes | `hubspot/visitEventClient.ts:5,35-51`, `hubspot/sendToHubSpot.ts:152-159,196` |
| 5 | `/scheduler/2026-03/meetings/meeting-links/book/availability-page/{slug}?timezone=Europe/Copenhagen&monthOffset=N` | GET | scheduler-link | **læs** (ledige tider) | `meetings/hubspotSchedulerClient.ts:116-131` |
| 6 | `/scheduler/2026-03/meetings/meeting-links/book/{slug}?timezone=…` | GET | scheduler-link | **læs** (booking-setup: `durations`, påkrævede `formFields`, `legalConsentOptions`) | `meetings/hubspotSchedulerClient.ts:304-315` |
| 7 | `/scheduler/2026-03/meetings/meeting-links/book?timezone=…` | POST | meeting | create (booking) | `meetings/hubspotSchedulerClient.ts:450-461` |
| 8 | `/crm/v3/objects/contacts/search` | POST | contact | **læs** (recovery efter timeout/5xx på #7) | `meetings/hubspotMeetingLookup.ts:62-84` |
| 9 | `/crm/v4/objects/contacts/{id}/associations/meetings?limit=50` | GET | association | **læs** (recovery) | `meetings/hubspotMeetingLookup.ts:90-94` |
| 10 | `/crm/v3/objects/meetings/batch/read` | POST | meeting | **læs** (`hs_meeting_start_time`, recovery) | `meetings/hubspotMeetingLookup.ts:101-112` |
| 11 | `/crm/v3/properties/contacts/beregner_voksen_1_nuvaerende_bank` | GET | property-definition | **læs** (option-liste til bank-vælgeren, cache 1 time) | `hubspot/hubspotContactBankOptions.ts:58-65`, brugt i `config/procedures.ts:54` |
| 12 | `/crm/v3/objects/contacts/{id}?properties=…` | GET | contact | **læs** (krydstjek-job) | `hubspot/crosscheck/contactLookupClient.ts:67` |
| 13 | `/crm/v3/objects/contacts/search` | POST | contact | **læs** (krydstjek-fallback) | `hubspot/crosscheck/contactLookupClient.ts:103` |
| 14 | `/crm/v3/objects/contacts?limit=1` | GET | contact | **læs** (health-probe før burst-alarm) | `alerts/checks/checkHubSpotBurstErrors.ts:25` |

(Stier i "Kode"-kolonnen er under `server/features/`.)

### Ops-scripts (ikke runtime)

`scripts/hubspot/send-test-lead.mjs` laver search + PATCH/POST på contacts, altså en **skrivning**
mod det token, der står i miljøet. `scripts/attribution-baseline-report.mjs`,
`audit-contacts*.mjs`, `backfill-test-sessions-hubspot.mjs`, `diag-*.mts` og `export_emails.py`
læser kun.

## 2. Trigger-kort

Standardflowet kører med `feature_sms_otp_enabled = true` (default `"true"`,
`server/features/config/procedures.ts:39-40`). Kontakttrinnet bliver så `3a` i stedet for `3`
(`client/src/features/calculator/routing/resolveNextStep.ts:67-69`).

| Brugertrin | Procedure | HubSpot-kald | Kode |
|---|---|---|---|
| 3a: navn, e-mail, samtykke, klik videre | `calculator.submitInitialLead` (ét lån) eller `calculator.submitInitialLeadMulti` | #1 → #2 eller #3 → #4 | klient `contact/submitInitialLead.ts:127-219` (telefon sendes som `""`, `:31`), `contact/Step3aContact.tsx:77-139` |
| 3b/3c: telefon + OTP | `sendOtp`, `verifyOtp` | ingen | |
| Efter verificeret OTP | `calculator.updatePhoneInHubSpot` | #1 → #3 | klient `contact/Step3cOtp.tsx:108-121`, server `leads/updatePhoneInHubSpot.ts:22-46` |
| 4a "Nej tak" | `calculator.updateLeadWithNej` (fire-and-forget) | #1 → #3 | `leadBooking/useEconomicResultFlow.ts:163-172` |
| 4a "Ja tak" uden verificeret telefon | `calculator.updateLeadWithDiamond` (fire-and-forget) | #1 → #3 | `useEconomicResultFlow.ts:150-162`, `result/Step4EconomicCheck.tsx:188-234` |
| 4a "Ja tak" med verificeret telefon → inline-kalender, vælg tid | `calculator.bookSelvbookMeeting`, derefter `updateLeadWithDiamond` med `keepSelvbookKonverteringspunkt: true` | (#6) → #7 → #1 → #3, derefter #1 → #3 | `Step4EconomicCheck.tsx:256-283`, `meetings/procedures.ts:172-243` |
| 4a "Ja tak", spring kalender over | `updateLeadWithDiamond` | #1 → #3 | `Step4EconomicCheck.tsx:236-254` |
| 4c resultatside: book (Ja uden booking, eller Nej der "skifter mening") | `bookSelvbookMeeting` | (#6) → #7 → #1 → #3 | `leadBooking/ResultPageMeetingSections.tsx:24-29,46-67` |
| Visning af kalender | `getMeetingAvailability` (ukachet), `warmMeetingSlot` (cache 20 s) | #5 | `meetings/procedures.ts:128-170` |

Klientstier er under `client/src/features/`.

Andre udløsere:

- **Uden SMS-OTP** (`feature_sms_otp_enabled = false`): trin `3` navigerer straks til 4a og kører
  så beregning + `submitInitialLead` i baggrunden, fire-and-forget, med den **uverificerede**
  telefon (`contact/Step3Contact.tsx:464-541`).
- **Legacy:** `calculator.submitLead` er monteret (`server/app/appRouter.ts:45`), men har ingen
  kalder i klienten på denne commit.
- **Cron:** `retry-failed-leads` hvert 15. minut gensender gemte payloads
  (`deploy/azure/cron-dispatch/dispatch.sh:14`, `failedLeads/retryFailedLeadsJob.ts:48-117`).
  Admin kan gensende manuelt (`failedLeads/adminProcedures.ts:28`,
  `adminAnalytics/failedLeadRetry.ts:20`).

Der sendes altså **flere gange** til samme kontakt. Hver skrivning er et separat
`sendToHubSpot`-kald med sin egen search, og hver payload er delvis. Kun de nøgler, der er med,
ændres (se §3, kodningsregler).

```mermaid
sequenceDiagram
    autonumber
    participant B as Browser
    participant V as v4 server
    participant H as HubSpot
    B->>V: submitInitialLead (trin 3a, navn og e-mail)
    V->>H: POST contacts/search (email)
    V->>H: POST contacts eller PATCH contacts/id
    V-->>H: POST events/v3/send (fire-and-forget)
    B->>V: verifyOtp og derefter updatePhoneInHubSpot
    V->>H: search og PATCH phone og mobilephone
    B->>V: getMeetingAvailability
    V->>H: GET availability-page/slug
    B->>V: bookSelvbookMeeting
    V->>H: GET meeting-links/book/slug (setup, cache 5 min)
    V->>H: POST meeting-links/book
    V->>H: search og PATCH leadtype og konverteringspunkt Selvbook
    B->>V: updateLeadWithDiamond (keepSelvbookKonverteringspunkt)
    V->>H: search og PATCH leadtype, resultat og auto_ai_svar__c
```

## 3. Properties pr. objekt

Alle skrivninger går gennem `sendToHubSpot` (`hubspot/sendToHubSpot.ts:284-331`). Den gør
følgende, i rækkefølge:

1. Lokal-host-skip (§7).
2. `sanitizeHubSpotPayload`: fjerner `leadtype__c`, medmindre værdien er `"Diamant"`, og fjerner
   `konverteringspunkt__c`, medmindre værdien er på whitelisten (`mapping/hubspotSanitize.ts:47-65`,
   `shared/hubspotEnums.ts:17,31-42`).
3. Afviser at sende uden `konverteringspunkt__c`. Det giver `logCritical` med notify og en række i
   `failed_leads` (`sendToHubSpot.ts:309-312`).

Kodningsregler (`hubspot/buildContactProperties.ts:58-73`):

- Nøgler lowercases, og værdier sendes som `String(value)`.
- `undefined`, `null` og `""` udelades. Et felt bliver altså **aldrig tømt**.
- Et bogstaveligt `0` udelades på 5 datofelter og 13 bolig-/lånefelter
  (`buildContactProperties.ts:14-45`).
- `hutk` sendes aldrig som property.
- Ved create sættes `lifecyclestage = "subscriber"`. Det svarer til "Ny" i portalen (hubspot-skill
  §5). Ved update sendes feltet ikke (`sendToHubSpot.ts:34,167-170`).
- Ved update fjernes first-touch-nøglerne, hvis kontakten allerede har en ikke-tom værdi
  (`sendToHubSpot.ts:228-230`, `shared/hubspotAttribution.ts:10-24,97-108`). Det gælder `ga`,
  `ga_session`, `fbp`, `fbc`, `gcl_au`, `ttp`, `li_fat_id`, `np_partnership_attr`, `gclid`,
  `gclid__c`, `fbclid`, `ttclid` og `landing_page`.

### 3.1 Contact: initial lead (`submitInitialLead` / `submitInitialLeadMulti`)

Payload: `leads/submitInitialLead.ts:151-299`, `leads/submitInitialLeadMulti.ts:127-258`.

**Kontakt og identitet**

| Property | Værdi | Kilde |
|---|---|---|
| `email` | lowercased, max 100 tegn | formular (`leads/contactSchemas.ts:39-44`) |
| `firstname`, `lastname` | saniteret, max 20/40 tegn, ingen cifre | formular |
| `phone`, `mobilephone` | `"+45 XX XX XX XX"`. På 3a er værdien `""` og udelades derfor | formular (`otp/danishPhone.ts:11-16`) |
| `address`, `city`, `zip` | Resights' rå data (ikke kundens rettelser) | `rawResightsData` |
| `country` | `"Denmark"` | konstant |
| `company` | `"<address>, <zip> <city>"` | afledt |

**Attribution** (klient: `client/src/platform/tracking/parseUtmParams.ts:81-137`,
`attributionCookies.ts:35-68`, `buildAttributionSubmitFields.ts:12-30`; server:
`shared/hubspotAttribution.ts:77-94`)

| Property | Værdi | Kilde / betingelse |
|---|---|---|
| `utm_source__c`, `utm_medium__c`, `utm_campaign__c`, `utm_content__c` | rå streng ≤255 | URL → `sessionStorage.finobo_utm_v1` → cookie `finobo_attribution_v1` (kun med marketing-samtykke). `utm_source` sættes til `"openai"` hvis kun `oppref` findes. **Ikke** first-touch |
| `gclid`, `gclid__c` | samme værdi i begge | URL `gclid`, renset for `"undefined"`/`"null"` (`shared/sanitizeClickId.ts:24-31`). Det samme gælder alle 11 tracking-id'er, se noten under tabellen |
| `fbclid`, `ttclid` | URL-click-id | samme |
| `ga`, `ga_session` | cookies `_ga`, `_ga_PK2HK1D1XV` | kun statistik-samtykke |
| `fbp`, `fbc`, `gcl_au`, `ttp`, `li_fat_id` | cookies `_fbp`, `_fbc`, `_gcl_au`, `_ttp`, `li_fat_id`. `li_fat_id` tages fra URL'en først | kun marketing-samtykke. `fbc` bygges aldrig ud fra `fbclid` |
| `np_partnership_attr` | cookie `fnb_np_attr` | kun marketing-samtykke (`attributionCookies.ts:63`) |
| `landing_page` | URL ved første UTM-landing, kun http/https | `utmData.landingPage` |
| `page_location` | `window.location.href` ved submit | klient |
| `cookie_consent_marketing`, `cookie_consent_statistics` | `"true"`/`"false"` | CookieInformation-valg |
| `client_ip_address`, `client_user_agent` | IP og UA (≤512 tegn) | request. Kun med marketing-samtykke (`mapping/buildVisitSignalsForHubSpot.ts:15-25`) |
| `posthog_distinct_id` | header `X-PostHog-Distinct-Id` | kun statistik-samtykke (`mapping/buildPostHogLinkForHubSpot.ts:16-24`) |
| `hubspot_user_token` | cookie `hubspotutk`, ≤64 tegn | `client/src/platform/tracking/hubspotUtk.ts:2-6` |

`utm_term`, `rdt_cid` og `oppref` læses i klienten, men sendes ikke.

**Rensning i v4** (ddb4a33, `shared/hubspotAttribution.ts:81-88`). `sanitizeClickId` renser ikke kun `gclid`, `fbclid` og
`ttclid` for den bogstavelige `undefined`/`null`, men alle 11 tracking-id'er: `gclid`, `fbclid`, `ttclid`, `ga`,
`ga_session`, `fbp`, `fbc`, `gcl_au`, `ttp`, `li_fat_id` og `np_partnership_attr`. Kun `hutk` og UTM-felterne går uden om
den. Derudover fjerner `sanitizeString` kontroltegn, HTML-tags, `javascript:`, `on…=`-handlere og zero-width-tegn i
UTM-felterne, de tre URL-click-id'er og `hutk`.

**Konvertering og samtykke**

| Property | Værdi |
|---|---|
| `konverteringspunkt__c` | `"Omlægningsberegner_v5"` (`KONVERTERINGSPUNKT_BASE`, `submitInitialLead.ts:278`) |
| `quiz_navn__c` | `"Omlægningsberegner"` eller `"Omlægningsberegner (Multi)"` |
| `dato_for_seneste_marketing_h_ndelse__c` | dagens dato kl. 00:00 UTC i epoch ms |
| `hs_legal_basis` | `"Freely given consent from contact"` |
| `hs_marketable_status` | `"true"` |
| `lifecyclestage` | `"subscriber"`, kun ved create |

`leadtype__c` og `resultat__ja_nej_til_okonomitjek_2` sendes **ikke** på dette trin. Requesten
afvises, hvis `consent !== true` (`submitInitialLead.ts:93-98`, `contactSchemas.ts:53`).

**Bolig.** `auto_*` bruger Resights først og kundens svar som fallback. `kunde_*` bruger kundens
svar først og Resights som fallback. Er ingen af dem gyldige, udelades feltet
(`mapping/autoFieldFallback.ts`).

| Property | Kilde |
|---|---|
| `auto_boligtype__c`, `auto_kvm_bolig__c`, `auto_rentetype__c`, `auto_seneste_vurderingsbel_b__c` | Resights → kunde. I multi uden kunde-fallback, undtagen `auto_rentetype__c` |
| `auto_seneste_vurderingsdato__c`, `auto_senest_handel__c` | Resights-dato i epoch ms (±1000 år-vagt, `hubspot/hubspotDates.ts`) |
| `auto_opf_rsels_r__c`, `auto_ndrings_r__c` | år → 1. januar 00:00 UTC i epoch ms |
| `auto_by_landzone__c` | `"Byzone"`/`"Landzone"` via `property/normalizeZone.ts` |
| `auto_gns_m2_pris_i_omr_det__c`, `auto_energim_rkning__c` | Resights |
| `auto_cvr_pa_adressen__c` | `"Ja"`/`"Nej"` fra `hasCVR`, ellers udeladt |
| `kunde_boligtype__c`, `kunde_kvm_bolig__c`, `kunde_boligv_rdi__c`, `kunde_rentetype__c`, `kunde_rentesats__c`, `kunde_l_betid__c`, `kunde_restg_ld__c` | kunde → Resights. I multi bruges det primære lån (første realkreditlån), `kunde_boligv_rdi__c = userPropertyValue` og `kunde_restg_ld__c = totalCurrentDebt` |

**Beregningsresultat**

| Property | Værdi |
|---|---|
| `friv_rdi_ekstern__c` | `freeEquity` |
| `resultat_bolig_vardi__c` | `userPropertyValue` |
| `boligv_rdi_ekstern__c`, `boligv_rdi__c` | Resights-vurdering, ellers kundens værdi |
| `boligg_ld_ekstern__c` | kundens restgæld (single) eller `totalCurrentDebt` (multi) |
| `realkreditl_n_type_ekstern__c`, `realkreditl_n_rente_ekstern__c`, `realkreditl_n_l_betid_r_ekstern__c` | lån 1 |
| `m_nedlig_besparelse_ekstern__c` | `max(0, monthlySavings)` |
| `arlig_besparelse_ekstern` | `max(0, yearlySavingsRounded)` som streng |
| `resultat__potentiel_nedsk_ring_i_restg_l_2` | `max(0, debtReduction)` |
| `auto_ai_svar__c` | `""` på dette trin, så feltet udelades |

**Lån** (`mapping/hubspotMultiLoan.ts:76-175`). Single-flowet bygger ét syntetisk realkreditlån og
sletter bagefter `g_ld_i_boliglan` (`submitInitialLead.ts:118-144`). Multi tillader 1-5 lån
(`submitInitialLeadMulti.ts:37`).

| Property | Værdi |
|---|---|
| `friv_rdi_bolig_1` | `freeEquity` |
| `antal_g_ld_i_realkredit_bolig_1` | antal realkreditlån som streng |
| `g_ld_i_realkredit_{n}`, `realkredit_rente_bolig_1__lan_{n}`, `realkredit_lbetid_bolig_1_lan_{n}` | restgæld, rente, løbetid |
| `realkredit_ydelse__pr_mdr__bolig_1__lan_{n}` | beregnet ydelse (rente-only hvis afdragsfrit) |
| `realkredit_med_uden_afdrag__bolig_1__lan_{n}` | `"Med afdrag"`/`"Uden afdrag"` |
| `realkredit_lanetype_lan_{n}_bolig_1` | `"Fastforrentet"`/`"Variabel"`/`"Andet"` (option-**værdi**, ikke label, `shared/mapLoanProductToHubSpot.ts:92-101`) |
| `realkredit_variabel_rente_bolig_1__lan_{n}` | `F-kort`, `F1`, `F3`, `F5`, `Danske Bolig Fri`, `Nordea Bolig Puls (Nordea Bolig Plus)`, `Rentemax` eller `Andet` |
| `realkredit_anden_variabel_rente_type_bolig_1__lan_{n}`, `anden_lanetype_bolig_1__lan_{n}` | fri tekst ved "Andet" |
| `note_til_realkreditlan` | lånets note (sidste lån med note vinder) |
| `refinansieringsdato_bolig_1__lan_{n}` | epoch ms |
| `g_ld_i_boliglan` | `"Ja"`/`"Nej"` (kun multi) |
| `boliglan_storrelse`, `boliglan_rente`, `boliglan_ydelse__pr_mdr_`, `boliglan_lbetid`, `boliglan_meduden_afdrag`, `boliglan_lanetype` | første banklån |
| `boliglan_brugt_til` / `boliglan_brugt_til__andet` | enum `Klimalån`/`Boligkøb`/`Renovering`/`Andet`, ellers `"Andet"` + fri tekst (`shared/hubspotEnums.ts:64-69`) |
| `note_til_boliglan` | note |
| `banklan_1_storrelse`, `banklan_1_rente`, `banklan_1_ydelse__pr_mdr_` | andet banklån (DSB-122) |

`x1_produkt_realkredit__c` og `x1_produkt_bankl_n__c` er typet og har en mapper
(`shared/mapLoanProductToHubSpot.ts:68-90`), men intet kalder den. De skrives altså ikke.

**Onboarding og forbrugsgæld** (`mapping/mapOnboardingToContactProperties.ts:6-16,43-105`,
`mapping/mapConsumerDebtToContactProperties.ts:10-16,24-56`). Grupper, som brugeren sprang over,
udelades.

| Property | Værdi |
|---|---|
| `beregner_personer_i_husstanden`, `beregner_personer_i_husstanden_born` | antal som streng (børn kun 0-9) |
| `beregner_voksen_{1,2}_lon_for_skat` | brutto pr. måned |
| `beregner_voksen_{1,2}_lon_efter_skat` | estimeret netto (`shared/estimateNetMonthlySalary.ts`) |
| `beregner_indbetaler_til_faste_udgifter` | faste udgifter pr. måned |
| `beregner_voksen_1_nuvaerende_bank` | option-værdi læst fra HubSpot (kald #11) |
| `beregner_formaal_med_forloebet` | label (`Renovering`, `Samle gæld`, `Skifte bank`, `Højere rådighedsbeløb`, `Hurtigere gældsafvikling`, `Køb noget stort`), eventuelt `" - <fri tekst>"` |
| `beregner_{billan,su_lan,forbrugslan,tillaegslan,skattegaeld}_{1,2}_{storrelse,rente,ydelse__pr_mdr_}` | højst to pr. type, aldrig 0 |

### 3.2 Contact: senere opdateringer (delvise payloads)

| Procedure | Properties | Kode |
|---|---|---|
| `updatePhoneInHubSpot` | `phone`, `mobilephone` = `"+45 XX XX XX XX"`, `konverteringspunkt__c = "Omlægningsberegner_v5"` | `leads/updatePhoneInHubSpot.ts:34-45` |
| `updateLeadWithDiamond` | `leadtype__c = "Diamant"`, `resultat__ja_nej_til_okonomitjek_2 = "Ja"`, `konverteringspunkt__c = "Diamant: Omlægningsberegner_v5"` eller `"Diamant: Selvbook"` (med `keepSelvbookKonverteringspunkt`), `auto_ai_svar__c` = AI-tekst | `leads/updateLeadOutcome.ts:54-64` |
| `updateLeadWithNej` | `konverteringspunkt__c = "Omlægningsberegner_v5"`, `resultat__ja_nej_til_okonomitjek_2 = "Nej"`, `auto_ai_svar__c` (hvis ikke tom). `leadtype__c` udelades bevidst, så portal-workflowet kan sætte Guld | `leads/updateLeadOutcome.ts:140-151` |
| `bookSelvbookMeeting` (CRM-sync efter booking) | `leadtype__c = "Diamant"`, `konverteringspunkt__c = "Diamant: Selvbook"` | `meetings/procedures.ts:47-63` |
| `submitLead` (legacy, ingen kalder) | fuld payload som 3.1 plus `auto_ai_svar__c`, `resultat__ja_nej_til_okonomitjek_2`, `leadtype__c` (kun Ja) og konverteringspunkt Diamant/base | `leads/submitLead.ts:137-303` |

Enum-værdier, v4 skriver:

- `konverteringspunkt__c`: `Omlægningsberegner_v5`, `Diamant: Omlægningsberegner_v5`,
  `Diamant: Selvbook`. Whitelisten tillader også v4- og v3-varianterne for retry af gamle
  payloads.
- `leadtype__c`: kun `Diamant`. `Guld` skrives aldrig af API'et.
- `lifecyclestage`: kun `subscriber`.
- v4 skriver ikke `hs_lead_status`, `hubspot_owner_id`, `pipeline` eller `dealstage`.

I prod-porten opretter workflowet `4677154037` "Contact - Set konverteringspunkt & opret deal
(selvbook ekskluderet)" dealen, og `4677155020` sætter lifecycle til "ny" via konverteringspunkt
(`docs/hubspotSync/deal-trace.md:288,294`). Ved selvbook sætter workflows bl.a. lifecycle og
Kundekonsulent (`docs/hubspotSync/deal-trace.md:257`).

### 3.3 Custom event (`/events/v3/send`)

| Felt | Værdi |
|---|---|
| `eventName` | `pe310519663_calculator_form_submit` |
| `email` | lowercased |
| `properties.hs_page_url` | `https://laaneberegner.finobo.dk/?konverteringspunkt=<værdi>` (hardcodet prod-host, også fra beta) |
| `properties.hs_page_title` | `"Finobo Låneberegner"` |
| `properties.hs_session_id` | `hubspotutk` |
| `properties.konverteringspunkt` | `konverteringspunkt__c` |

### 3.4 Meeting (Scheduler book-body)

Bygges i `meetings/hubspotSchedulerClient.ts:212-246`.

| Felt | Værdi |
|---|---|
| `slug` | `HUBSPOT_MEETING_SLUG`, default `dsoerensen/selvbook-okonomitjek` |
| `firstName`, `lastName`, `email` | fra klienten (ikke valideret mod HubSpot-kontakten) |
| `startTime`, `duration` | valgt tid. `duration` bliver den eneste tilladte, hvis linket kun har én (`:203-210`) |
| `timezone` | `Europe/Copenhagen` |
| `guestEmails`, `likelyAvailableUserIds` | `[]` |
| `formFields` | for hvert påkrævet felt på linket. Kun `mobilephone` (E.164 `+45XXXXXXXX`) er understøttet. Ethvert andet påkrævet felt giver booking-fejl (`:223-228`) |
| `legalConsentResponses` | `{ communicationTypeId, consented: true }` for hvert påkrævet samtykke-felt på linket (`:240-244`) |

## 4. Dedup og identitet

- **Nøglen er kun e-mail.** Search sker med `email EQ` lowercased og `limit 1`, og det første hit
  bruges (`sendToHubSpot.ts:215-234`). Telefon indgår ikke.
- Der gemmes intet HubSpot-id til genbrug. `hubspotContactId` skrives kun i den krypterede vault
  (24 timers TTL, `leadVault/leadAuditVault.ts:10`) og bruges kun af krydstjekket.
- **Genbesøg med samme e-mail** fører til PATCH af alt, der sendes. Undtaget er first-touch-nøglerne
  (bevares) og `lifecyclestage` (røres ikke). Navn, adresse, alle beregnings- og lånefelter og
  `utm_*__c` overskrives. `konverteringspunkt__c` sættes tilbage til
  `Omlægningsberegner_v5` (se Åbne spørgsmål).
- Mødet: Scheduler-API'et får e-mail og navn og finder/opretter selv kontakten i HubSpot. v4 kobler
  ikke noget.
- Dobbelt-submit: `submitInitialLead` har rate-limit på 5/min/IP + Turnstile
  (`submitInitialLead.ts:76-91`) og en klient-ref (`Step3aContact.tsx:92`). In-memory-dedup på
  30 s findes kun for legacy-`submitLead` (`leads/duplicateSubmissionGuard.ts:11-24`).

## 5. Associations

v4 opretter **ingen** associations og har ingen association type ids i koden. Kontakt↔møde laver
HubSpot selv ved Scheduler-booking. v4 læser kun den association ved recovery (kald #9, v4 API).
Kontakt↔deal kommer fra portal-workflows (§3.2).

## 6. Fejladfærd

| Situation | Adfærd | Kode |
|---|---|---|
| Timeout på search/upsert/event | **Ingen** (`fetch` uden `AbortSignal`) | `hubspotContactsClient.ts:38,68`, `visitEventClient.ts:35` |
| Timeout på Scheduler | 15 s på setup og book, 3 s på recovery-search, ingen på availability | `hubspotSchedulerClient.ts:15-16,125,431,460` |
| Retry i requesten | Op til 3 forsøg, **kun** ved 400 med `PROPERTY_DOESNT_EXIST`/`INVALID_OPTION`. De afviste properties fjernes, men aldrig `konverteringspunkt__c`, `email` eller `leadtype__c`. Ingen retry ved 429, 5xx eller netværksfejl | `hubspot/upsertContactWithRetry.ts:4-11,55-80`, `hubspot/hubspotErrors.ts:3-6` |
| Search- eller upsert-fejl | `error_logs` (critical ved 401/403, ellers error med notify, warning ved 409/`INVALID_EMAIL`), række i `failed_leads` (fuld payload, ukrypteret JSON), vault-række | `sendToHubSpot.ts:86-150,237-256`, `hubspot/logUpsertFailure.ts` |
| Mangler token | `logCritical` + `failed_leads` | `sendToHubSpot.ts:314-320` |
| Klassifikation | `INVALID_EMAIL`, "ugyldig property" og "valideringsfejl" bliver `failed` med det samme. Alt andet (også 409) bliver `pending` | `failedLeads/leadErrorClassification.ts:19-40` |
| Cron-retry | Hvert 15. min, højst 30 pr. kørsel, 10 min backoff, højst 6 forsøg, derefter `failed` + `logCritical` med notify. Status `retrying` sættes før afsendelse. Job-retry er 0, så en tick aldrig dobbeltposter | `failedLeads/failedLeadQueue.ts:23,29`, `retryFailedLeadsJob.ts:41,48-117`, `deploy/azure/cron-dispatch-job.yaml:25-30` |
| Hvad brugeren ser | `sendToHubSpot` kaster ikke. Procedurerne svarer `{ success: false, hubspotStatus }`, men klienten reagerer kun på exceptions. 3a fejler kun ved rate-limit, Turnstile, samtykke eller Zod ("Vi kunne ikke gemme dine oplysninger…"). Step 4-opdateringer er fire-and-forget. Fejl i telefon-PATCH viser "Dit nummer er bekræftet, men vi kunne ikke gemme det…" og fortsætter | `Step3aContact.tsx:122-127`, `Step3cOtp.tsx:110-121`, `useEconomicResultFlow.ts:150-173` |
| Alarmer | Over 10 HubSpot-fejl/min i 5 minutter → probe med backoff → mail. Krydstjek 4 gange i døgnet (vault mod HubSpot) + daglig digest. Notify går til ejer-mail | `alerts/checks/checkHubSpotBurstErrors.ts:58-85`, `hubspot/crosscheck/*`, `platform/logging/errorLog.ts:72-80` |
| Kø/outbox | Ingen outbox. `failed_leads` er en efter-fejl-kø, ikke en transaktionel outbox | |

## 7. Miljøer og test-trafik

| Navn | Formål | Kode |
|---|---|---|
| `HUBSPOT_ACCESS_TOKEN` | det eneste token, til alle kald | `platform/env/env.ts:32,159-161` |
| `HUBSPOT_MEETING_SLUG` | Scheduler-link, default `dsoerensen/selvbook-okonomitjek` | `env.ts:162-166` |
| `HUBSPOT_SYNC_ON_LOCALHOST` | slår kontakt-sync til på localhost | `env.ts:33-34` |
| `HUBSPOT_WEBHOOK_URL` | parses, men bruges ikke | `env.ts:31,69` |
| `PII_VAULT_HMAC_KEY` | nøgle til booking-guard. Uden den bookes der uden guard | `meetings/selvbookAttemptKey.ts:5-15` |

- Der er **ingen** portal-id-konfiguration, ingen sandbox/prod-switch og intet
  `accountType`-tjek. Prod-portal-id `144844872` står kun i et link i alarm-mails
  (`alerts/alertEmail.ts:12`).
- **Beta = prod-HubSpot.** Beta bruger samme Key Vault (`kv-prod-laaneberegner`), samme token og
  samme database (`wiki/Deploy-to-Azure.md:244-252`, `AGENTS.md:91`). Indtil commit `6c07557`
  (PR #129, 2026-10-12) oprettede/opdaterede beta kun test-kontakter (fornavn `Test…` eller
  e-mail `test…`/`@example.com`). Den gating er fjernet. `skipped_not_test_lead` og
  `skipped_real_contact` findes nu kun som legacy-statusser (`shared/hubspotSyncStatus.ts:2-7`),
  og `hubspot/hubspotTestContact.ts` er ubrugt.
- Localhost springer kun `sendToHubSpot` over (`sendToHubSpot.ts:289-296`, værter i
  `platform/http/hosts.ts:160-164`). Scheduler-kaldene og bank-option-læsningen er ikke
  host-gatede.
- Test-leads (`isInternalTestLead`: fornavn `test…`, e-mail `test…`/`example.*`, source `test:`)
  markeres kun som interne i v4's egen analytics (`leads/markTestLeadSessionInternal.ts:12-25`).
  De sendes stadig til HubSpot, og intet på HubSpot-kontakten markerer dem som test.
  Krydstjekket udelader dem.
- **Downstream i portalen:** tre sGTM-workflows (Guld, Diamant, Selvbook) starter, når
  `konverteringspunkt__c` ændres til de værdier, v4 skriver. De bruger re-enrollment hver gang og
  sender konverteringer til annonceplatformene (`hubspot-workflows/README.md:24-38`). Den
  medsendte kode regner `laaneberegner-beta.finobo.dk` som beregner-host
  (`hubspot-workflows/sgtmConversion.cjs:36`). Et PostHog-workflow sender
  `conversion_selvbook` uden miljø-property (`hubspot-workflows/posthogSelvbook.cjs:60-72`).
- Prod-cronen (BASE_URL = prod-FQDN, `ENABLE_HUBSPOT=true`) dræner `failed_leads` i den fælles
  database. Den gensender altså også beta-leads (`deploy/azure/cron-dispatch-job.yaml:44-58`).

## 8. Møder og booking

**Slot-læsning.** Kald #5 med `monthOffset` 0-12. Svaret bucketes pr. varighed, og bucketen
tættest på 20 minutter bruges (`hubspotSchedulerClient.ts:90-114`). `getMeetingAvailability` går
direkte til HubSpot. `warmMeetingSlot` bruger en månedscache på 20 s med in-flight-dedup og
rate-limit 40/min/IP (`meetings/meetingAvailabilityCache.ts:8-9`, `procedures.ts:139-170`).

**Book** (`bookSelvbookMeeting`, `procedures.ts:172-243`, rate-limit 10/min/IP):

1. `attemptKey = HMAC-SHA256(PII_VAULT_HMAC_KEY, "selvbook:<email>:<startMillisUtc>")`.
2. Lås rækken med `SELECT … FOR UPDATE` i transaktion (`selvbookBookingAttempt.repository.ts:65-125`):
   - `succeeded` → returnér `duplicate_success` uden nyt HubSpot-kald.
   - `pending` med gyldig lease → `MEETING_BOOKING_IN_PROGRESS_MESSAGE` (CONFLICT).
   - Ellers sæt `pending` med lease på 60 s og fortsæt.
3. `bookHubSpotMeeting` (`hubspotSchedulerClient.ts:395-555`):
   - Afvis, hvis tiden mangler i en frisk månedscache.
   - Hent setup (cache 5 min) og POST book (15 s).
   - Ved 5xx eller timeout: én recovery-søgning (#8-#10, match ±60 s på `hs_meeting_start_time`).
     Fandt den intet: `MEETING_BOOKING_NOT_CONFIRMED_MESSAGE` (GATEWAY_TIMEOUT), og rækken
     efterlades `pending`.
   - Ved 4xx: "slot taken" (CONFLICT) eller "kunne ikke booke" (BAD_REQUEST), og rækken sættes til
     `failed`.
4. Succes: rækken sættes til `succeeded` med `hubspotMeetingId` = `calendarEventId` (Outlook-id,
   op til 512 tegn efter PR #127, `drizzle/0017_selvbook_meeting_id_length.sql`). En fejl ved
   markeringen logges, men fejler ikke svaret.
5. Derefter CRM-sync af `leadtype__c` + `Diamant: Selvbook` (§3.2). Fejler den, svarer
   proceduren `success: false`. Klienten betragter mødet som booket, fordi den kun fanger
   exceptions (`useBookSelvbookMeeting.ts:66-76`), og opdateringen havner i `failed_leads`.

**Tabellen `selvbook_booking_attempt`** (`drizzle/0016_selvbook_booking_attempt.sql`,
`drizzle/schema.ts:701-714`):

| Kolonne | Indhold |
|---|---|
| `attemptKey` | varchar(64), unik |
| `status` | enum `pending`/`succeeded`/`failed` |
| `leaseExpiresAt` | lease på 60 s |
| `hubspotMeetingId` | varchar(512) |
| `expiresAt` | mødestart + 24 timer, slettes af data-retention (`dataRetention/dataRetention.ts:75-78`) |
| `createdAt`, `updatedAt` | tidsstempler |

Der er én række pr. nøgle, og et nyt forsøg **overskriver** rækken. Guarden gælder samme e-mail +
samme starttid. En anden tid for samme e-mail er tilladt.

**Logning af forsøg:**

- `error_logs` får "HubSpot book phases (ms)" med `outcome` = `success`/`rejected`/`http_5xx`/
  `timeout`/`error`/`search_hit`/`search_miss`/`search_error` og fasetider
  (`hubspotSchedulerClient.ts:326-340`), samt "Selvbook meeting mutation phases (ms)"
  (`procedures.ts:231-235`).
- PostHog-eventet `calculator_meeting_booking_failed` får `reason` =
  `slot_taken`/`not_confirmed`/`in_progress`/`hubspot_rejected`/`unknown`
  (`meetings/captureMeetingBookingFailed.ts:10-33`, `procedures.ts:65-71`).
- Klienten har en ref-lås og `retry: false` (`useBookSelvbookMeeting.ts:29-31,59-62`).

PR #126 noterer selv, at allerede oprettede dubletmøder ikke ryddes op.

**Konverteringspunkt efter booking (PR #129).** Efter en succesfuld inline-booking kører
step 4-flowet med `keepSelvbookKonverteringspunkt: true`. Så sender `updateLeadWithDiamond`
`Diamant: Selvbook` i stedet for `Diamant: Omlægningsberegner_v5`, mens Diamant, Ja og AI-tekst
sendes som før (`updateLeadOutcome.ts:29-30,59-61`). Det gælder også manuel retry fra fejlskærmen
via `inlineSelvbookBookedRef` (`Step4EconomicCheck.tsx:256-283,285-308`). Uden flaget ville den
senere Diamant-opdatering overskrive Selvbook. Booking fra resultatsiden sker efter step 4 og
bevarer derfor Selvbook uden flaget.

## 9. Er det envejs?

Ja, hvad angår forretningsdata. Der er intet webhook-endpoint (`HUBSPOT_WEBHOOK_URL` er ubrugt), og
ingen HubSpot-værdi (lead status, owner, deal stage, lifecycle) gemmes som v4-tilstand. Disse
læsninger påvirker dog v4:

- First-touch-søgningen bestemmer, hvilke nøgler en PATCH udelader (§3).
- Bank-option-listen (#11) bestemmer bank-vælgerens værdier i UI'et, cachet 1 time.
- Slot-læsningen (#5) styrer kalenderen. Recovery (#8-#10) skriver `hubspotMeetingId` i
  attempt-rækken.
- Krydstjekket (#12-#13) skriver fund til `hubspot_sync_audit_runs` og markerer vault-rækker
  (`hubspot/crosscheck/runCrosscheck.ts:1-11`, `crosscheck.repository.ts:33-47`).

Portalens custom-code-workflows sender data fra HubSpot til sGTM og PostHog. Det går ud af
HubSpot, ikke ind i v4.

## 10. Persondata, der sendes

| Kategori | Felter | Modtager |
|---|---|---|
| Identitet og kontakt | `email`, `firstname`, `lastname`, `phone`, `mobilephone`, `address`, `city`, `zip`, `country`, `company` (fuld adresse) | contact, Scheduler (e-mail, navn, mobil), custom event (e-mail) |
| Online-identifikatorer | `client_ip_address`, `client_user_agent`, `hubspot_user_token`, `posthog_distinct_id`, cookies `ga`, `ga_session`, `fbp`, `fbc`, `gcl_au`, `ttp`, `li_fat_id`, `np_partnership_attr`, click-ids `gclid`, `gclid__c`, `fbclid`, `ttclid`, URL'er `landing_page`, `page_location` | contact, custom event (`hs_session_id`) |
| Samtykke | `cookie_consent_marketing`, `cookie_consent_statistics`, `hs_legal_basis`, `hs_marketable_status`, Scheduler `legalConsentResponses` | contact, meeting |
| Økonomi | brutto- og nettoløn pr. voksen, husstand og børn, faste udgifter, bank, alle realkredit- og banklån (gæld, rente, løbetid, ydelse, type), forbrugsgæld inkl. skattegæld, friværdi, besparelser | contact |
| Bolig | Resights-data (vurdering, m², handelsdato, energimærke, zone, CVR på adressen) | contact |
| Fri tekst | `beregner_formaal_med_forloebet`, `note_til_realkreditlan`, `note_til_boliglan`, `boliglan_brugt_til__andet`, `*_anden_*`. `auto_ai_svar__c` genereres med fornavnet som input | contact |
| Mødetid | `startTime` | meeting |

Lokalt i v4 ligger fuld payload ukrypteret i `failed_leads` (`drizzle/schema.ts:178-188`) og
krypteret i vaulten (24 timer). Attempt-tabellen holder kun en HMAC.

## Åbne spørgsmål

1. **Beta rammer prod-KPI'er.**
   - Evidens: §7. Beta skriver rigtige kontakter i prod-portalen (`wiki/Deploy-to-Azure.md:248`),
     ændrer `konverteringspunkt__c`, og sGTM-workflowet regner beta-hosten som beregneren
     (`sgtmConversion.cjs:36`). DoD for PLAT-596 og PLAT-602 kræver det modsatte.
   - v4 har ingen mekanisme at portere her. Spørgsmål: hvad er det rigtige værn?
2. **Booking på beta booker en rigtig rådgivers kalender.**
   - Evidens: slug `dsoerensen/selvbook-okonomitjek` (`env.ts:164`), og `calendarEventId` er et
     Outlook-id (PR #127).
   - Spørgsmål: findes der et tilsvarende meeting-link med forbundet kalender i den nye sandbox?
     Er linket personligt eller round-robin?
3. **Tidspunkt for initial lead.**
   - Evidens: v4 opretter kontakten på trin 3a, *før* OTP, uden telefon (klient
     `submitInitialLead.ts:31`). PLAT-540 siger "on successful OTP verify" og nævner
     "contact/deal". v4 opretter ingen deal.
   - Spørgsmål: hvilken timing gælder for porten, og skal der være en deal?
4. **E-mail alene autoriserer skrivninger.**
   - Evidens: `updateLeadWithDiamond`/`updateLeadWithNej` tager kun e-mail
     (`updateLeadOutcome.ts:25-31,118-125`). `submitInitialLead` PATCHer en eksisterende kontakts
     navn og adresse ud fra e-mail. `bookSelvbookMeeting` har intet OTP-tjek på serveren
     (`procedures.ts:37-45`); kun klienten kræver `phoneVerified`.
   - Spørgsmål: port tro, eller bind skrivningerne til sessionen/proof?
5. **Genbesøg nedgraderer konverteringspunktet.**
   - Evidens: trin 3 sender altid `Omlægningsberegner_v5` (`submitInitialLead.ts:278`), også når
     kontakten allerede har fx `Diamant: Selvbook`, og Guld-workflowet re-enroller "every time".
   - Spørgsmål: ønsket adfærd?
6. **Retry-rækkefølge.**
   - Evidens: en initial payload i `failed_leads` gensendes 10 min til flere timer senere og
     PATCHer alt igen, inklusive base-konverteringspunkt, også selv om en nyere
     Diamant-/Selvbook-opdatering er lykkedes i mellemtiden (`retryFailedLeadsJob.ts:69`).
     Omvendt opretter en delvis opdatering en ny kontakt (kun med de delvise felter +
     `subscriber`), hvis search intet finder.
   - Spørgsmål: skal porten have ordning eller versionsvagt?
7. **Search er eventually consistent.**
   - Evidens: v4's egen kommentar siger 30 s til minutter (`crosscheck/contactLookupClient.ts:87-89`).
     Opdateringerne i trin 3c/4 kommer sekunder efter create. En miss giver en create-forespørgsel
     på en eksisterende e-mail, og 409 havner som `pending` i køen.
   - v4 håndterer det ikke specielt. Spørgsmål: skal porten gemme contact-id fra create og PATCHe
     direkte?
8. **Skrivebeskyttede eller tvivlsomme properties.**
   - Evidens: v4 skriver `hs_marketable_status: "true"`, men hubspot-skill §5 siger, at alle fire
     `hs_marketable_*` er `readOnlyValue: true`. v4 skriver også `hubspot_user_token`, som v4's
     egne docs kalder en standard-property (`docs/archive/changelogs/CHANGELOG-FULL.md:279`); den
     forekommer ikke i `docs/hubspotSync/`. 400-retryen fjerner kun
     `PROPERTY_DOESNT_EXIST`/`INVALID_OPTION`.
   - Spørgsmål: accepterer, ignorerer eller afviser portalen dem? Det kan afgøres med et læsekald
     på property-definitionerne.
9. **Automatisk samtykke ved booking.**
   - Evidens: v4 svarer `consented: true` på hvert påkrævet `communicationTypeId` på meeting-linket
     (`hubspotSchedulerClient.ts:240-244`). Brugerens samtykke er én checkbox
     (`contactSchemas.ts:53`), og samtykketeksten kendes ikke af serveren. Typerne læses ved
     runtime fra linket, så portal-forskelle i id'er rammer ikke.
   - Spørgsmål: dækker beregnerens samtykke disse kommunikationstyper?
10. **Persondata i `failed_leads`.**
    - Evidens: rækker i `pending`/`failed`/`retrying` slettes aldrig automatisk, kun `success`
      efter 30 dage (`dataRetention.ts:62-68`).
    - Spørgsmål: retention for en eventuel ny kø?
11. **Ingen timeout på contact-kald** (`hubspotContactsClient.ts:38,68`).
    - Spørgsmål: hvilken grænse i porten?
12. **"Nej"-bruger der booker fra resultatsiden.**
    - Evidens: kontakten får `leadtype__c = "Diamant"` og `Diamant: Selvbook`, mens
      `resultat__ja_nej_til_okonomitjek_2` forbliver `"Nej"` (`ResultPageMeetingSections.tsx:46-67`,
      `procedures.ts:52-56`).
    - Spørgsmål: korrekt?
13. **Omfang af double-book-guard og forsøgslog.**
    - Evidens: v4 blokerer kun samme e-mail + samme starttid, og attempt-rækken overskrives pr.
      forsøg. "Hvert forsøg kan forespørges" findes kun via `error_logs` (90 dages retention) og
      PostHog. PLAT-601's acceptkriterium "every attempt is queryable" går videre end v4.
    - Spørgsmål: én række pr. forsøg?
14. **Custom event-navnet er portal-specifikt.**
    - Evidens: `pe310519663_…`, og fejl logges kun til konsollen (`visitEventClient.ts:53-63`).
      `hs_page_url` peger altid på prod-hosten.
    - Spørgsmål: findes eventet i sandboxen, og skal det porteres?
15. **Ubrugt kode.** `x1_produkt_*`-mapperen og legacy-`submitLead`-endpointet er ubrugt.
    - Spørgsmål: uden for porten?
