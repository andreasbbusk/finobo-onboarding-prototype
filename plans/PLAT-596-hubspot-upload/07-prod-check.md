# Prod HubSpot check before the PLAT-596 upload (2026-10-22)

Read-only. Prod = portal 144844872 (STANDARD, Europe/Copenhagen, DKK). Sandbox = 149544227 (SANDBOX, Europe/Copenhagen, DKK; timezone and currency are correct, measured).
Code read from worktree `plat596-wo-1021` at 471a7812. Labels: **measured** = read from the live portal in this session; **inferred** = my reading of definitions plus code.

> **Orchestrator note:** a 4th or 5th mortgage (§1, §4) cannot reach `CalculationWrite`. Both calculator routes refuse more than 3 `realkredit` (`CalculatorFieldRules.MaxMortgageLoans`, #540), and only `/calculators/refinancing/public` uploads. It is not a prod blocker.

Method note: I used `curl` GET with the two service keys (property list, workflow list/definitions, meeting links, account-info) instead of the MCP tools, because the MCP tools return a 750-property catalog into context. All calls were GETs. Nothing was written to either portal and no contact, deal or meeting record was read. One sandbox deviation from the brief: I read the sandbox with `curl` GET, not with the `mcp__hubspot_sandbox__*` tools.

## 1. Properties

Collected from `ContactPropertyNames.cs` and `FirstTouchProperties.cs` (110 distinct names for slots 1-3, 130 incl. slots 4-5 as the code builds them). `konverteringspunkt__c` and `leadtype__c` are in the list; their literals are free text (see below). `Writes/*Write.cs` add no property names beyond those two files (they all go through `ContactPropertyNames`/`FirstTouchProperties`).

### Result (measured)

- All 110 names for slots 1-3 and every non-slot name **exist in prod**, with the **same `type`, `fieldType`, `hasUniqueValue`, read-only and calculated flags as the sandbox**. Only `groupName` differs (prod `bolig_1`, `laaneberegner`, `sporing_og_samtykke`, `lead_og_marketing` vs the sandbox copy's groups); cosmetic, no write effect.
- **Slot 4 and 5 mortgage properties exist in neither portal** (20 names: `g_ld_i_realkredit_{4,5}`, `realkredit_rente_bolig_1__lan_{4,5}`, `realkredit_lbetid_bolig_1_lan_{4,5}`, `realkredit_ydelse__pr_mdr__bolig_1__lan_{4,5}`, `realkredit_med_uden_afdrag__bolig_1__lan_{4,5}`, `realkredit_lanetype_lan_{4,5}_bolig_1`, `realkredit_variabel_rente_bolig_1__lan_{4,5}`, `realkredit_anden_variabel_rente_type_bolig_1__lan_{4,5}`, `anden_lanetype_bolig_1__lan_{4,5}`, `refinansieringsdato_bolig_1__lan_{4,5}`). This answers the skill's open question: prod does not have them.
- `CalculationWrite.AddLoans` has no cap: a 4th mortgage calls `ContactPropertyNames.MortgageDebt(4)` etc. HubSpot rejects unknown properties with a 400 (PROPERTY_DOESNT_EXIST), so the whole PATCH/create for that contact fails (inferred from HubSpot behaviour, not tested). `antal_g_ld_i_realkredit_bolig_1` is a select with options `1`,`2`,`3` only in both portals (measured), so a count of 4 is an invalid option 400 as well. Same in the sandbox, so this is not a prod-vs-sandbox difference, but it is a prod write blocker for any lead with 4 or more mortgages. The plan says PLAT-651 (slots 4-5) is not required for prod; if the API or web caps mortgages at 3 elsewhere, this is moot (I did not find a cap in `Writes/`; not checked in onboarding validation).
- Read-only: only `hs_marketable_status` (`modificationMetadata.readOnlyValue: true`, enumeration `true`/`false`, labels Marketing contact / Non-marketing contact) in **both** portals. `LeadWrite` sends `"true"`; the handoff records HubSpot silently ignoring it (sandbox), prod should behave the same (inferred). The prod workflow `Set konverteringspunkt & opret deal` sets it (see section 2). No property we write is calculated in either portal.
- `hs_legal_basis`: options in prod and sandbox are identical; `Freely given consent from contact` is present (measured).
- `lifecyclestage`: `subscriber` present in both (measured); `lead` is relabelled "Selvbook" in prod per the skill, and the code only sets it on create.

### Option values the code sends vs prod (measured)

| property | values sent | present in prod? | prod-vs-sandbox option diff |
|---|---|---|---|
| `g_ld_i_boliglan` | `Ja`, `Nej` | yes | none |
| `boliglan_meduden_afdrag`, `realkredit_med_uden_afdrag__bolig_1__lan_1..3` | `Med afdrag`, `Uden afdrag` | yes | none |
| `auto_rentetype__c`, `kunde_rentetype__c` | `Fast`, `Variabel` (also `Rentetilpasning` exists) | yes | none |
| `realkredit_lanetype_lan_{1..3}_bolig_1`, `boliglan_lanetype` | `Fastforrentet`, `Variabel`, `Andet` | yes (value `Fastforrentet`, label `Fast`) | none |
| `realkredit_variabel_rente_bolig_1__lan_{1..3}` | `F-kort`, `F1`, `F3`, `F5`, `Rentemax`, `Andet` | yes (8 options, also Danske Bolig Fri, Nordea Bolig Puls (Nordea Bolig Plus)) | none |
| `antal_g_ld_i_realkredit_bolig_1` | `1`,`2`,`3` | yes, max 3 | none |
| `hs_legal_basis` | `Freely given consent from contact` | yes | none |
| `lifecyclestage` | `subscriber` (create only) | yes | none |
| `hs_marketable_status` | `true` | exists, read-only | none |

The enumeration option sets for all 18 enumeration properties we write are **identical** between prod and sandbox (value sets compared: 0 only-in-prod, 0 only-in-sandbox).

Free-text properties (type string, no options, writable, same in both): `konverteringspunkt__c` (`Platform_Onboarding`, `Diamant: Selvbook`), `leadtype__c` (`Diamant`), `resultat__ja_nej_til_okonomitjek_2` (`Ja`/`Nej`), `quiz_navn__c` (`Platform Onboarding`), `country` (`Danmark`), `auto_boligtype__c`, `kunde_boligtype__c`, `realkreditl_n_type_ekstern__c` (textarea). So none of those can 400 on a value (measured, type/fieldType/options).

### Full per-property table (measured, prod and sandbox equal)

| property | type / fieldType (prod = sandbox) | read-only | enumeration options sent by code |
|---|---|---|---|
| `address` | string / text | no |  |
| `anden_lanetype_bolig_1__lan_1` | string / text | no |  |
| `anden_lanetype_bolig_1__lan_2` | string / text | no |  |
| `anden_lanetype_bolig_1__lan_3` | string / text | no |  |
| `anden_lanetype_bolig_1__lan_4` | MISSING in prod and sandbox | | |
| `anden_lanetype_bolig_1__lan_5` | MISSING in prod and sandbox | | |
| `antal_g_ld_i_realkredit_bolig_1` | enumeration / select | no | enum, 3 options, identical in sandbox |
| `arlig_besparelse_ekstern` | string / textarea | no |  |
| `auto_boligtype__c` | string / textarea | no |  |
| `auto_kvm_bolig__c` | number / number | no |  |
| `auto_opf_rsels_r__c` | date / date | no |  |
| `auto_rentetype__c` | enumeration / select | no | enum, 3 options, identical in sandbox |
| `auto_senest_handel__c` | date / date | no |  |
| `auto_seneste_vurderingsbel_b__c` | number / number | no |  |
| `auto_seneste_vurderingsdato__c` | date / date | no |  |
| `banklan_1_rente` | number / number | no |  |
| `banklan_1_storrelse` | number / number | no |  |
| `banklan_1_ydelse__pr_mdr_` | number / number | no |  |
| `boligg_ld_ekstern__c` | number / number | no |  |
| `boliglan_lanetype` | enumeration / select | no | enum, 3 options, identical in sandbox |
| `boliglan_lbetid` | number / number | no |  |
| `boliglan_meduden_afdrag` | enumeration / select | no | enum, 2 options, identical in sandbox |
| `boliglan_rente` | number / number | no |  |
| `boliglan_storrelse` | number / number | no |  |
| `boliglan_ydelse__pr_mdr_` | number / number | no |  |
| `boligv_rdi__c` | number / number | no |  |
| `boligv_rdi_ekstern__c` | number / number | no |  |
| `city` | string / text | no |  |
| `client_ip_address` | string / text | no |  |
| `client_user_agent` | string / text | no |  |
| `company` | string / text | no |  |
| `cookie_consent_marketing` | bool / booleancheckbox | no |  |
| `cookie_consent_statistics` | bool / booleancheckbox | no |  |
| `country` | string / text | no |  |
| `dato_for_seneste_marketing_h_ndelse__c` | date / date | no |  |
| `email` | string / text | no |  |
| `fbc` | string / text | no |  |
| `fbclid` | string / textarea | no |  |
| `fbp` | string / text | no |  |
| `firstname` | string / text | no |  |
| `friv_rdi_bolig_1` | number / number | no |  |
| `friv_rdi_ekstern__c` | string / textarea | no |  |
| `g_ld_i_boliglan` | enumeration / select | no | enum, 2 options, identical in sandbox |
| `g_ld_i_realkredit_1` | number / number | no |  |
| `g_ld_i_realkredit_2` | number / number | no |  |
| `g_ld_i_realkredit_3` | number / number | no |  |
| `g_ld_i_realkredit_4` | MISSING in prod and sandbox | | |
| `g_ld_i_realkredit_5` | MISSING in prod and sandbox | | |
| `ga` | string / text | no |  |
| `ga_session` | string / text | no |  |
| `gcl_au` | string / text | no |  |
| `gclid` | string / textarea | no |  |
| `gclid__c` | string / textarea | no |  |
| `hs_legal_basis` | enumeration / checkbox | no | enum, 6 options, identical in sandbox |
| `hs_marketable_status` | enumeration / booleancheckbox | yes | enum, 2 options, identical in sandbox |
| `hubspot_user_token` | string / text | no |  |
| `konverteringspunkt__c` | string / text | no |  |
| `kunde_boligtype__c` | string / textarea | no |  |
| `kunde_boligv_rdi__c` | number / number | no |  |
| `kunde_kvm_bolig__c` | number / number | no |  |
| `kunde_l_betid__c` | number / number | no |  |
| `kunde_rentesats__c` | number / number | no |  |
| `kunde_rentetype__c` | enumeration / select | no | enum, 3 options, identical in sandbox |
| `kunde_restg_ld__c` | number / number | no |  |
| `landing_page` | string / text | no |  |
| `lastname` | string / text | no |  |
| `leadtype__c` | string / text | no |  |
| `li_fat_id` | string / text | no |  |
| `lifecyclestage` | enumeration / radio | no | enum, 6 options, identical in sandbox |
| `m_nedlig_besparelse_ekstern__c` | string / textarea | no |  |
| `note_til_boliglan` | string / text | no |  |
| `note_til_realkreditlan` | string / textarea | no |  |
| `np_partnership_attr` | string / text | no |  |
| `page_location` | string / text | no |  |
| `phone` | string / phonenumber | no |  |
| `posthog_distinct_id` | string / text | no |  |
| `quiz_navn__c` | string / text | no |  |
| `realkredit_anden_variabel_rente_type_bolig_1__lan_1` | string / text | no |  |
| `realkredit_anden_variabel_rente_type_bolig_1__lan_2` | string / text | no |  |
| `realkredit_anden_variabel_rente_type_bolig_1__lan_3` | string / text | no |  |
| `realkredit_anden_variabel_rente_type_bolig_1__lan_4` | MISSING in prod and sandbox | | |
| `realkredit_anden_variabel_rente_type_bolig_1__lan_5` | MISSING in prod and sandbox | | |
| `realkredit_lanetype_lan_1_bolig_1` | enumeration / select | no | enum, 3 options, identical in sandbox |
| `realkredit_lanetype_lan_2_bolig_1` | enumeration / select | no | enum, 3 options, identical in sandbox |
| `realkredit_lanetype_lan_3_bolig_1` | enumeration / select | no | enum, 3 options, identical in sandbox |
| `realkredit_lanetype_lan_4_bolig_1` | MISSING in prod and sandbox | | |
| `realkredit_lanetype_lan_5_bolig_1` | MISSING in prod and sandbox | | |
| `realkredit_lbetid_bolig_1_lan_1` | number / number | no |  |
| `realkredit_lbetid_bolig_1_lan_2` | number / number | no |  |
| `realkredit_lbetid_bolig_1_lan_3` | number / number | no |  |
| `realkredit_lbetid_bolig_1_lan_4` | MISSING in prod and sandbox | | |
| `realkredit_lbetid_bolig_1_lan_5` | MISSING in prod and sandbox | | |
| `realkredit_med_uden_afdrag__bolig_1__lan_1` | enumeration / select | no | enum, 2 options, identical in sandbox |
| `realkredit_med_uden_afdrag__bolig_1__lan_2` | enumeration / select | no | enum, 2 options, identical in sandbox |
| `realkredit_med_uden_afdrag__bolig_1__lan_3` | enumeration / select | no | enum, 2 options, identical in sandbox |
| `realkredit_med_uden_afdrag__bolig_1__lan_4` | MISSING in prod and sandbox | | |
| `realkredit_med_uden_afdrag__bolig_1__lan_5` | MISSING in prod and sandbox | | |
| `realkredit_rente_bolig_1__lan_1` | number / number | no |  |
| `realkredit_rente_bolig_1__lan_2` | number / number | no |  |
| `realkredit_rente_bolig_1__lan_3` | number / number | no |  |
| `realkredit_rente_bolig_1__lan_4` | MISSING in prod and sandbox | | |
| `realkredit_rente_bolig_1__lan_5` | MISSING in prod and sandbox | | |
| `realkredit_variabel_rente_bolig_1__lan_1` | enumeration / select | no | enum, 8 options, identical in sandbox |
| `realkredit_variabel_rente_bolig_1__lan_2` | enumeration / select | no | enum, 8 options, identical in sandbox |
| `realkredit_variabel_rente_bolig_1__lan_3` | enumeration / select | no | enum, 8 options, identical in sandbox |
| `realkredit_variabel_rente_bolig_1__lan_4` | MISSING in prod and sandbox | | |
| `realkredit_variabel_rente_bolig_1__lan_5` | MISSING in prod and sandbox | | |
| `realkredit_ydelse__pr_mdr__bolig_1__lan_1` | number / number | no |  |
| `realkredit_ydelse__pr_mdr__bolig_1__lan_2` | number / number | no |  |
| `realkredit_ydelse__pr_mdr__bolig_1__lan_3` | number / number | no |  |
| `realkredit_ydelse__pr_mdr__bolig_1__lan_4` | MISSING in prod and sandbox | | |
| `realkredit_ydelse__pr_mdr__bolig_1__lan_5` | MISSING in prod and sandbox | | |
| `realkreditl_n_l_betid_r_ekstern__c` | number / number | no |  |
| `realkreditl_n_rente_ekstern__c` | number / number | no |  |
| `realkreditl_n_type_ekstern__c` | string / textarea | no |  |
| `refinansieringsdato_bolig_1__lan_1` | date / date | no |  |
| `refinansieringsdato_bolig_1__lan_2` | date / date | no |  |
| `refinansieringsdato_bolig_1__lan_3` | date / date | no |  |
| `refinansieringsdato_bolig_1__lan_4` | MISSING in prod and sandbox | | |
| `refinansieringsdato_bolig_1__lan_5` | MISSING in prod and sandbox | | |
| `resultat__ja_nej_til_okonomitjek_2` | string / text | no |  |
| `resultat__potentiel_nedsk_ring_i_restg_l_2` | string / text | no |  |
| `resultat_bolig_vardi__c` | number / number | no |  |
| `ttclid` | string / textarea | no |  |
| `ttp` | string / text | no |  |
| `utm_campaign__c` | string / text | no |  |
| `utm_content__c` | string / text | no |  |
| `utm_medium__c` | string / text | no |  |
| `utm_source__c` | string / textarea | no |  |
| `zip` | string / text | no |  |

## 2. Prod workflows

### What I could and could not read

- **Prod `GET /automation/v4/flows/4676998387` returns 403 MISSING_SCOPES** (measured). The prod key has no `automation` scope, as the skill says. I could not read any prod workflow: name, enabled flag and definition are all unread.
- The plan folder gives only these ids: `4676998387`, `4677154037` ("Contact - Set konverteringspunkt & opret deal (selvbook ekskluderet)"), `4677155020` ("Contact - Opdater lifecycle stage til 'ny' via konverteringspunkt"), `4677012708`, `4677040352`. The "9 prod workflows" are **not enumerated in the plan folder**. The only list is `docs/hubspotSync/workflow-dependencies.md:287`, "9 flows enrol on `konverteringspunkt__c` on contact" (an August audit of the 2026-08-04 prod copy, not today's prod). No sandbox flow contains the string `Platform_Onboarding` (measured over all 412 sandbox flows), so "filter on `Platform_Onboarding`" is not what the copy shows; the flows filter on `konverteringspunkt__c` with `IS_KNOWN`/`CONTAINS`/`IS_EQUAL_TO` conditions. Prod may have been edited since 2026-10-14; unread.
- I read the **sandbox copy** (412 flows, ids renumbered `5102...`, so I matched by name; the names match the audit's prod names). **Enabled state is unknown for all of them**: every sandbox flow has `isEnabled: false`, which the skill says is not preserved by the copy. Prod reportedly has 247 of 319 active.

### Contact flows whose enrolment is met by our writes (sandbox definition, inferred match to prod by name)

A write sets `konverteringspunkt__c = Platform_Onboarding` (every write), `leadtype__c = Diamant` + `resultat__ja_nej_til_okonomitjek_2 = Ja` (Ja step), `resultat... = Nej` (Nej), and `konverteringspunkt__c = Diamant: Selvbook` (K5). "Contains" checks are case-insensitive in HubSpot lists (inferred).

| prod id (audit) / sandbox id | name | enabled | enrolment (measured, sandbox) | main actions (measured, sandbox) | which of our writes enrol it (inferred) |
|---|---|---|---|---|---|
| 4677155020 / 5102047459 | Contact - Opdater lifecycle stage til "ny" via konverteringspunkt | unknown (sandbox off) | `konverteringspunkt__c IS_KNOWN`; re-enrols when it changes | sets `lifecyclestage = subscriber` (after a branch) | every write (any `konverteringspunkt__c`) |
| 4677154037 / 5102402809 | Contact - Set konverteringspunkt & opret deal (selvbook ekskluderet) | unknown | `konverteringspunkt__c IS_KNOWN` AND does not contain `Selvbook` / `Diamant: Inbound` (with or without `dato_for_seneste_marketing_h_ndelse__c IS_KNOWN`); re-enrols on changes of either property | stamps `dato_for_seneste_marketing_h_ndelse__c`, branch on existing deal / selvbook, **creates a deal** (dealstage 1555219700, dealname from name+address, copies `resultat__ja_nej_til_okonomitjek_2`, marketing date, kundens_situation), delay 8 min, **sets marketing status MARKETABLE**, **subscribes `380001343` (Marketing Information) with legal basis `LEGITIMATE_INTEREST_PQL`** | every write with `Platform_Onboarding`. NOT the `Diamant: Selvbook` write (excluded by `Selvbook`) |
| (sandbox only name match) 5102376137 | Webhook: Hubspot funnel to TikTok | unknown | `konverteringspunkt__c IS_KNOWN`, re-enrols on change | **webhook action**, then delay 3 min | every write. The webhook target is unread (action fields not printed). This sends data to TikTok on each write. In the audit it is the "Hubspot funnel to TikTok" flow, id not in the plan |
| 4676998387 / 5102377177 | Opret Leadtype = Diamant, hvis "Diamant" i konverteringspunkt backup løsning | unknown | `konverteringspunkt__c CONTAINS Diamant` AND `leadtype__c DOES_NOT_CONTAIN diamant/Diamant` | sets `leadtype__c = Diamant` | **not** `Platform_Onboarding` (does not contain "Diamant", measured text). **Yes** for `Diamant: Selvbook` when `leadtype__c` is set to something not containing Diamant (e.g. Guld); with leadtype empty HubSpot's `includeObjectsWithNoValueSet: false` suggests no match (inferred, uncertain). It does not enrol on `leadtype__c = Diamant` itself; the handoff's phrase "enrols on `leadtype__c = Diamant`" is not what the definition says (it enrols on konverteringspunkt containing Diamant, and writes leadtype). The plan P2 text matches the definition |
| 4676979938 / 5102402770 | Contact: Diamant back-up flow > sætter til Diamant hvis diamant i konverteringspunkt | unknown | OR: `leadtype__c CONTAINS Diamant` OR `konverteringspunkt__c CONTAINS Diamant`; unenrols when criteria stop matching | sets `leadtype__c = Diamant`, delay 2 min | the Ja write (`leadtype__c = Diamant`) and `Diamant: Selvbook` |
| 5102412002 | Contact - 2 (diamanter) 2 dage efter lead, ingen opkald endnu "vil du på vip listen?" | unknown | `leadtype__c CONTAINS Diamant` AND `konverteringspunkt__c DOES_NOT_CONTAIN Selvbook` (plus more conditions I did not decode) | not read in detail | Ja write |
| 5102376185 | Kundekontakt - SMS: KK - Negativt outcome første forsøg ved diamant | unknown | konverteringspunkt CONTAINS Diamant AND leadtype CONTAINS Diamant, not Selvbook (plus more) | not read | only `Diamant: Selvbook`-excluded; Platform_Onboarding does not contain Diamant, so no |
| 5102401772 | Kundekontakt - Mail & SMS: Diamant - hvis de ikke har fået opkald den dag de beder om opkald | unknown | `leadtype__c = Diamant` and konverteringspunkt CONTAINS Diamant | not read | not Platform_Onboarding; not Ja alone |
| 5102052573, 5102402804, 5102088425 | Selvbook SMS flows ("1 time før 1. Screening", "mislykket 1. opkald efter 40 min", "1. opkald forsinket (40 min)") | unknown | konverteringspunkt `Diamant: Selvbook` / contains `Selvbook` | send SMS / tasks | `Diamant: Selvbook` write (K5) |
| 5102401764 / 5102051573 | Guld back-up flow / "Hvis UKENDT leadtype sæt Guld" | unknown | `leadtype__c` unknown / not Diamant or Guld | set `leadtype__c = Guld` | `Platform_Onboarding` writes without a `leadtype__c` (leadtype blank) will be sent to Guld. Inferred |

Flows that do **not** match `Platform_Onboarding`: the ones filtering on `CONTAINS Omlægningsberegner`, `Boligberegner`, `Scratcher`, `Selvbook`-only, `Diamant: Inbound`, `Diamant: Lead henvisningsside...`, `Diamant: Kom forrest i køen`, and the `quiz_navn__c = Finobo - ...` scratcher flows (our `quiz_navn__c` is `Platform Onboarding`). That includes the 'Omlægningsberegner - Nurture flow' (5102052548) and 'Omlægningsberegner resultat' (5102377172), which v4's `Omlægningsberegner_v5` used to hit. Moving to `Platform_Onboarding` therefore silently drops the nurture mail series and the result mail (inferred from the CONTAINS values). Decide whether that is intended.

Other conclusions that matter:
- A prod write of `Platform_Onboarding` on a **new** contact: lifecycle -> `subscriber`, a deal is created, the contact is marked marketing and opted in to subscription `380001343`, and a TikTok webhook fires. That is the intended prod behaviour per the plan, but it is a real customer pipeline from the first write (inferred, workflows' enabled state unread).
- Sandbox flows are all off, so the sandbox cannot show any of this; the only confirmation would be a prod write.
- The plan (P2) says `4676998387` must be changed before prod to enrol on `leadtype__c` or `Platform_Onboarding` instead of the text "Diamant". Confirmed as a real condition: `Platform_Onboarding` alone does not trigger it. With our Ja write, leadtype is already set directly, so it is only needed for the `Diamant: Selvbook` write if leadtype could be absent.

## 3. v4's prod meeting link

`GET /scheduler/v3/meetings/meeting-links` returned 200, total 78 (measured). Listing works on prod, unlike the sandbox quirk in the handoff.

The v4 slug (`01-v4-hubspot-upload.md:307`, `HUBSPOT_MEETING_SLUG` default): **`dsoerensen/selvbook-okonomitjek`**.

| field | value (measured) |
|---|---|
| link id, name | 20291240 (`GET .../book` linkId), "Selvbook økonomitjek - 30 min" |
| type | **ROUND_ROBIN_CALENDAR** (not personal) |
| organizer / members | organizerUserId 76354835 (Dennis Sørensen), 10 users in `userIdsOfLinkMembers`; the booking setup shows `ownerPrioritized: false` |
| durations | exactly one: **1,800,000 ms (30 min)** |
| availability | every day 480-1200 minutes (08:00-20:00), start increment 15 min, `weeksToAdvertise` 2, `meetingBufferTime` 0 |
| other links with similar names | `dsoerensen/selvbook-okonomitjek-kundehenvisning` (ROUND_ROBIN_CALENDAR, 7 members, "Kundehenvisning") and `mikkel-bols-toustrup/selvbook-raadgivningsmode` (ROUND_ROBIN_CALENDAR, 14 members) |
| required form fields | **`mobilephone` (phonenumber, `isRequired: true`)**. No other required field. |
| consent | `legalConsentEnabled: true`; `processingConsentType: IMPLICIT`; one **required** communication checkbox, `communicationTypeId: "380001343"` (Marketing Information), label "Jeg accepterer betingelserne"; `legitimateInterestSubscriptionTypes: [380001342]`; `legitimateInterestLegalBasis: LEGITIMATE_INTEREST_PQL`; `isLegitimateInterest: false` |
| guests / redirect / language | `canAddGuests: false`; redirect `https://finobo.dk/tak-for-din-booking-20-min/`; language `da` |

Endpoint note: the setup read works as `GET /scheduler/2026-03/meetings/meeting-links/book/dsoerensen%2Fselvbook-okonomitjek?timezone=Europe/Copenhagen` (also under `/scheduler/v3/...`). A raw slash in the slug (`.../book/dsoerensen/selvbook-okonomitjek`) returns 404, so the slug must be URL-encoded (`%2F`) in the path. I did not call the book endpoint.

### Differences from the sandbox link (`rbossen`, per plan.md:907 and the handoff) that change behaviour

1. **Round robin vs personal.** The plan keeps `unique (meeting_slug, starts_at)` "because both links are personal" (plan.md:749). On prod the link is round robin with 10 members: two people can book the same start time with different advisers, so the unique index would refuse a second booking HubSpot would accept (conservative, not a double-booking risk; but capacity per slot differs), and the slot list is the union across members. Decide whether the guard should stay per slug+time.
2. **Required `mobilephone` form field on prod; none on the sandbox link.** The plan drops `mobilephone` from contact writes (René, 2026-10-15), but the booking POST must send `mobilephone` as a form field, or the book call fails (HubSpot rejects a missing required field, inferred). The sandbox test would never have caught this.
3. **Required consent checkbox for `380001343`** on prod, none on the sandbox link ("no consent boxes"). The booking payload must send `legalConsentResponses` for communicationTypeId `380001343` as `consented: true` (v4 does the same, plan decision 9). Subscription type ids are portal-specific; resolve by name (skill section 5): `380001343` is Marketing Information in prod.
4. **Duration** 30 min on prod vs 1 sandbox length of unknown value; `HubSpotMeetingScheduler` requires exactly one duration, prod satisfies it.
5. The Selvbook workflows (SMS 1 hour before, 40 min follow-up, Deal creation) key on `konverteringspunkt__c = Diamant: Selvbook`, which K5 writes after a booking; booking itself also creates the meeting through HubSpot, which other prod workflows may react to (unread, 403).

## 4. Summary of blockers and behaviour changes

Blockers for a prod write:
- None for the contact property set in slots 1-3: every property exists, with matching type and options, and no option value we send is missing.
- A lead with 4 or more mortgages fails in prod (and sandbox): slot 4-5 properties missing, `antal_g_ld_i_realkredit_bolig_1` has no option 4. Check that the product caps mortgages at 3, or build PLAT-651 first.
- Booking (not the contact write): the prod link requires `mobilephone` and the `380001343` consent checkbox.

Not read: all prod workflows (403 `automation` scope), so enabled flags and current enrolment criteria in prod are unknown; the 9 workflows are not listed with ids anywhere in the plan folder; the TikTok webhook target; remaining details of the Diamant-lead flows.
