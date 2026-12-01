# PLAT-651: dybdegennemgang af husstandsmodulet

**Skrevet:** 2026-10-21 · **Kode:** `integration/PLAT-596-hubspot-upload` på `bd4cb77e` · **Til:** René

Stier: .NET-stier udelader `apps/api/src/FinoboPlatform.`. Tests står under `apps/api/tests/`. Migrationer står under
`apps/api/tools/FinoboPlatform.Migrator/Sql/Schema/` og skrives `Schema/`. v4-stier er i v4-repoet på `ddb4a33`. Jira er
læst 2026-10-21. Intet er kørt. En påstand, der kun hviler på læsning af en kodesti, er mærket **læst, ikke kørt**.

## Kort fortalt

- Modulet er en **husstand som en id** plus `platform.person.household_id`. Voksne og børn er samme tabel (`is_child`),
  og indkomsten er en append-only række i `platform.economy` pr. voksen. Invitationen af en partner er `platform.household_invite`.
- **Backenden er bygget og merget.** Webben på integration kalder kun invitationens landing og accept. Husstandssiden ligger
  på ikke-mergede frontend-branches.
- **HubSpot-delen af PLAT-251 er aldrig bygget**, selvom PLAT-251 står som Done. Den bad om KK Playbook-felterne, som er
  **deal**-properties. §4.8 sigter efter v4's `beregner_*` på **kontakten**. Det er to forskellige mål (HD1).
- Modulet har det, der skal til for husstand og løn. Det har ikke bank, faste udgifter, forbrugsgæld eller formål (H2, H4).
- De største huller er ikke data, men **hvem**: hvis kontakt får husstanden, hvis samtykke gælder, og hvad der sker med
  en værdi, der forsvinder (HD2-HD5).
- Modulet har fejl, der ikke rører HubSpot: et link med kun netto giver 500, et barn med login kan skrive i forældrenes
  husstand, og fem-dages-reglen for indkomst er ikke koblet på (§6).

## 1. Hvad modulet gør

**User story (epic PLAT-249).** Kundecentret indsamler i dag husstandsdata i telefonen. Epicen giver leadet en husstandsprofil,
som det selv ser og retter: navn, fødselsdato, jobtitel, ansættelsesdato og brutto- og nettoløn for hver voksen, og navn,
alder og deltid for hvert barn. Kundecentret skal have data i HubSpot uden opkald. Børns navne må aldrig nå HubSpot.

**Hvem bruger det.**

- **Den indloggede voksne.** Ser husstanden, tilføjer en voksen eller et barn som placeholder (en person-række uden login),
  retter enhver i husstanden, fjerner en placeholder, inviterer en partner, trækker invitationen tilbage og forlader husstanden.
- **Den inviterede partner.** Får en mail med et token. Uden login: signup med tokenet, så login lægges på den person-række,
  invitationen peger på. Med login: logger ind og accepterer. Bagefter kan partneren det samme som den første voksne.
- **Børn** er rækker, ikke brugere. Et barn har normalt intet login, men se O2 og O3.

**Tilstand i Jira (læst 2026-10-21).**

| Jira | Type | Status | Indhold |
| --- | --- | --- | --- |
| PLAT-249 | Epic | Ready for Review | Hele modulet. Blokerer PLAT-651 |
| PLAT-273 | Story | Done | Provisionering ved signup og `GET /household` |
| PLAT-251 | Story | Done | Personer, indkomst og `PATCH /person/{id}`. AC'en kræver sync til "HubSpot KK Playbook fields" og `personer_i_husstanden___born`. Den sync findes ikke |
| PLAT-400 | Story | Done | Send, accept og leave. AC'en nævner også afslag og en notifikation i platformen, som ikke er bygget |
| PLAT-575, -576, -577, -578, -581, -583 | Bug | Done | Invitationsfejl. PLAT-577 er Done, men en skippet test siger, at fejlen findes (O3) |
| PLAT-252 | Story (web) | In Testing | Børn i UI. Fejlbeskeder og bekræftelser er åbne |
| PLAT-418 | Story (web) | In Testing | Voksne i UI. E-mail og telefon på voksen 2 og en "mangler"-markering er åbne |
| PLAT-419 | Story (web) | In Progress | Invitationen i UI. Venter på inviterens fornavn på landing-opslaget, som backenden ikke giver (`Core/Invites/InviteLanding.cs:8`) |
| PLAT-651 | Task | To Do | Denne opgave. Venter på PLAT-249 og på, at frontenden kobler husstanden på onboarding |

**PR #428** (LasseLDD) merget `integration/PLAT-249-household` ind i `staging` 2026-10-20. Beskrivelsen siger, at browsertesten
på dev stadig manglede, og tjeklisten er ikke krydset af.

**Ikke bygget, selvom en tekst lover det:**

- HubSpot-sync (PLAT-251 AC). `plans/household/README.md:17` lagde HubSpot uden for 251.
- Husstandsstørrelse i onboarding. Epicen siger, at antal voksne og børn fanges i beregner-onboardingen. `CreateAccountRequest`
  har intet felt til det, og alle kald provisionerer én voksen og ingen børn (O6).
- Nudge efter booking (epicen).
- Afslag på en invitation og en notifikation i platformen (PLAT-400 AC). PLAT-419 droppede afslaget.
- Rettelse af indkomst inden for fem dage (O5).

## 2. Arkitektur

### 2.1 Lag og filer

| Lag | Mappe | Hvad der bor der |
| --- | --- | --- |
| HTTP | `Api/Modules/Household/` | `HouseholdEndpoints`, `HouseholdRoutes`, DTO'er, `HouseholdModuleStartup` |
| HTTP | `Api/Modules/Person/` | `PATCH /person/{id}` og de to indkomst-læsninger, `HouseholdPersonWrite`, `EconomyWrite` |
| Domæne | `Core/Modules/Household/` | `HouseholdService`, snapshots, `HouseholdPersonPatch`, `HouseholdFieldRules`, `HouseholdMessages`, portene |
| Domæne | `Core/Invites/` | `IInvite<TDraft>`, `IInviteeRepository`, `InviteLanding`, `Invitee` |
| Adapter | `Infrastructure/Persistence/Households/` | `HouseholdRepository` og én klasse pr. område: provisionering, opslag, medlemskab, patch, leave, send, revoke, landing, accept, signup |
| SQL | `Schema/` | `20260901120000_household.sql` til `20261014120000_household_invite_mailed_at.sql` (§2.4) |
| Docs | `docs/api/modules/household.md`, `docs/api/modules/person.md` | Mekanismen. Planerne i `plans/household/` |

`HouseholdService` implementerer både `IHouseholdService` og `IInvite<HouseholdInvite>` (`Core/Modules/Household/HouseholdService.cs:16-21`).
`HouseholdRepository` implementerer både `IHouseholdRepository` og `IInviteeRepository` og delegerer hvert kald til en områdeklasse
(`Infrastructure/Persistence/Households/HouseholdRepository.cs:16-50`). Auth og onboarding bruger husstanden gennem de to porte:
`OnboardingService` provisionerer og slår den inviterede op (`Core/Modules/Onboarding/OnboardingService.cs:51-62`), og
`Registration` provisionerer ved en almindelig signup (`Core/Modules/Auth/Registration.cs:136-160`).

### 2.2 Endpoints og guards

| Rute | Guard | Rate limit | Svar | Kode |
| --- | --- | --- | --- | --- |
| `GET /household` | `RequireAuth` | | snapshot. Provisionerer én voksen, når personen ingen husstand har | `Api/Modules/Household/HouseholdEndpoints.cs:39`, `HouseholdService.cs:32-50` |
| `POST /household/link` | `RequireAuth` | | snapshot | `HouseholdEndpoints.cs:40`, `Households/HouseholdMembership.cs:54-86` |
| `POST /household/unlink` | `RequireAuth` | | snapshot | `HouseholdEndpoints.cs:41`, `HouseholdMembership.cs:108-138` |
| `PATCH /person/{id}` | `RequireAuth` | | snapshot | `Api/Modules/Person/PersonEndpoints.cs:35,96-108`, `Households/HouseholdMemberPatching.cs:50-84` |
| `GET /person/{id}/economy`, `GET /person/{id}/economy/history` | `RequireAuth` | | indkomst | `PersonEndpoints.cs:36-37,110-130` |
| `POST /household/invite` | `RequireAuth` | `householdInviteSend`, 5 pr. 15 min | 204 | `HouseholdEndpoints.cs:42-44`, `HouseholdService.cs:112-129` |
| `DELETE /household/invite` | `RequireAuth` | | 204 | `HouseholdEndpoints.cs:45` |
| `GET /household/invite?token=` | ingen | `householdInviteResolve`, 60 pr. min | `has_login` | `HouseholdEndpoints.cs:29-33` |
| `POST /household/invite/accept` | `RequireAuth` | | 204 | `HouseholdEndpoints.cs:46` |
| `POST /household/leave` | `RequireAuth` | | 204 | `HouseholdEndpoints.cs:47` |
| `POST /auth/signup/invite` (auth) | ingen | `signup` | flow-id og maskeret adresse | `Api/Modules/Auth/AuthEndpoints.cs:38-40` |
| `POST /onboarding/create-account` med `inviteToken` | proof-cookie | | flow-id | `OnboardingService.cs:51-53,145-159` |

Alle ruter med session har kun `RequireAuth`. Telefon-guarden blev fjernet 2026-10-02 (`68af4405`), men
`docs/api/modules/household.md:191-195,262-264` beskriver den stadig (O13). `AuthGuardContractTests.cs:74-90` pinner guardene.

### 2.3 Reglerne, og hvor de bor

`HouseholdService` er næsten ren gennemstilling. Efter en skrivning læser den husstanden igen og returnerer snapshottet
(`HouseholdService.cs:53-85`). Reglerne bor i Infrastructure, fordi de skal køre under husstandens `FOR UPDATE`-lås (O8).

| Regel | Hvor |
| --- | --- |
| Højst 2 voksne og 10 børn. C# tjekker under låsen, og en trigger tjekker igen | `Core/Modules/Household/HouseholdFieldRules.cs:11,14`, `Households/HouseholdMemberRules.cs:23-39`, `Schema/20260909120000_household_economy.sql:68-108` |
| En voksen bliver aldrig et barn. Et barn får aldrig en indkomst-række | `household_economy.sql:114-142,241-260` |
| Indkomst er append-only. Kun seneste række må rettes, og en række slettes kun med personen | `household_economy.sql:151-233` |
| 0 til 10.000.000 kr., og netto højst brutto | `household_economy.sql:22-27`, `Core/Modules/Person/PersonFieldRules.cs:42`, `Api/Modules/Person/Requests/EconomyWrite.cs:59-73` |
| Job og ansættelsesdato kun på en voksen. Deltid kun på et barn | `Api/Modules/Household/Requests/LinkPersonRequest.cs:22-45`, `Core/Modules/Household/HouseholdPersonPatch.cs:36-51`, `Schema/20260901120000_household.sql:48-53` |
| E-mail og telefon kan ikke rettes på en person med login | `HouseholdPersonPatch.cs:53-56` |
| Én person pr. `lower(email)` | `Schema/20260921120000_person_email_unique_index.sql:13-15`. Overtrædelsen bliver 400 på link, patch og send (`HouseholdMembership.cs:27-30`, `HouseholdMemberPatching.cs:36-39`, `HouseholdInviteSending.cs:94-97`) |
| Unlink kun af en placeholder eller et barn. En person med login skal bruge leave | `HouseholdMembership.cs:130-133` |
| Send: ikke egen adresse, ikke en partner med login, ikke en husstand med to voksne med login | `Households/HouseholdInviteSending.cs:246-266` |
| Én live invitation pr. husstand. Live kræver `mailed_at`, og en ny sendt invitation tilbagekalder den gamle | `Households/HouseholdLiveInvite.cs:10-14`, `HouseholdInviteSending.cs:145-180` |
| Invitationen lever 1 døgn | `HouseholdFieldRules.cs:21`, `Households/HouseholdOptions.cs:16` |
| Accept: kalderen skal være den inviterede person. Loftet over voksne gælder. Personen flyttes, og den gamle husstand slettes med placeholders og børn, hvis ingen med login er tilbage | `Households/HouseholdInviteAcceptance.cs:47-67,162-182` |
| Leave: den sidste voksne med login må ikke gå | `Households/HouseholdLeaving.cs:53-60` |

### 2.4 Datamodellen

```mermaid
erDiagram
    household ||--o{ person : "household_id"
    person ||--o{ economy : "person_id"
    household ||--o{ household_invite : "household_id"
    person ||--o{ household_invite : "invited_person_id"
    person ||--o{ household_invite : "invited_by_person_id"

    household {
        uuid id PK
        timestamptz created_at
    }

    person {
        uuid id PK
        uuid auth_user_id
        uuid household_id FK
        boolean is_child
        boolean is_part_time
        text first_name
        text last_name
        date date_of_birth
        text job_title
        date hired_on
        text email
        text phone
    }

    economy {
        uuid id PK
        uuid person_id FK
        timestamptz created_at
        numeric gross_income_monthly
        numeric net_income_monthly
    }

    household_invite {
        uuid id PK
        uuid household_id FK
        uuid invited_by_person_id FK
        uuid invited_person_id FK
        text token_hash
        timestamptz expires_at
        timestamptz mailed_at
        timestamptz accepted_at
        timestamptz revoked_at
        timestamptz created_at
    }
```

| Tabel | Nøgler og constraints | RLS og grants | Migration |
| --- | --- | --- | --- |
| `platform.household` | Kun `id` og `created_at` | `select` til `authenticated`, policy `id = current_household_id()` | `Schema/20260901120000_household.sql:17-27,93-95` |
| `platform.person` (husstandskolonnerne) | `household_id` FK med `on delete set null`. `is_part_time` kun på barn. Uden husstand ingen `is_child`. Indeks `(household_id, is_child, created_at, id)` og unikt `lower(email)` | Policy `person: select household` lægges oven på `select own`. Ingen skrive-grant på de nye kolonner | `household.sql:38-53,97-100`, `Schema/20260901120100_household_person_index.sql:5-6`, `Schema/20260902120000_create_household.sql`, `person_email_unique_index.sql:13-15` |
| `platform.economy` | FK `person_id` med cascade. `numeric(12,2)`, 0 til 10.000.000, netto højst brutto. Triggere for loft, barn, append-only og sletning | `select` og policy via personens husstand | `Schema/20260909120000_household_economy.sql` |
| `platform.household_invite` | FK til husstand og inviteret med cascade, til afsender uden. `token_hash` unik og 64 hex. Ikke sig selv, ikke både accepteret og tilbagekaldt, udløb efter oprettelse | Kolonne-grant på alt undtagen `token_hash`. Policy via `current_household_id()` | `Schema/20260916120000_household_invite.sql:15-33,59-72`, `Schema/20261014120000_household_invite_mailed_at.sql:8-9` |

`platform.current_household_id()` er `SECURITY DEFINER` og giver kalderens husstand **kun for en voksen** (`household.sql:70-81`).
Et barn med login læser derfor kun sin egen række. Alle husstandens skrivninger kører som `service_role` (`RunAsBackendAsync`), og
autorisationen er C#'s opslag på `auth_user_id` (`HouseholdMemberRules.cs:12-19`). Læsningerne kører som brugeren under RLS
(`Households/HouseholdLookup.cs:22-33`). `tests/FinoboPlatform.IntegrationTests/Persistence/PolicyMatrix.cs:85-96` dækker husstandens select-policies.

### 2.5 Flowet

```mermaid
flowchart TD
    Signup["Signup uden token"] --> Prov["Provisionering: en voksen, ingen boern"]
    Read["GET /household for en person uden husstand"] --> Prov
    Prov --> HH[("household og person.household_id")]
    HH --> Edit["link, unlink, PATCH /person/id"]
    Edit -- "svarer med snapshot" --> Snap["HouseholdSnapshot"]
    HH --> Send["POST /household/invite"]
    Send -- "placeholder eller personen med adressen" --> Mail["Mail med token"]
    Mail --> Land["GET /household/invite: has_login"]
    Land -- "intet login" --> TokenSignup["Signup med token: login paa den inviterede"]
    Land -- "har login" --> Login["Login"]
    TokenSignup --> Accept["POST /household/invite/accept"]
    Login --> Accept
    Accept -- "flytter personen og sletter en forladt husstand" --> HH
    HH --> Leave["POST /household/leave: household_id nulstilles"]
```

**Link** indsætter en person-række i kalderens husstand under låsen. Indkomst i bodyen giver én `economy`-række i samme
`SaveChanges`. Uden tal skrives ingen række (`HouseholdMembership.cs:54-86`).

**Unlink** sletter person-rækken. Triggeren `person_drop_economy_on_delete` tager indkomsten med (`household_economy.sql:213-233`).

**Send** er to korte transaktioner med mailen imellem (`HouseholdService.cs:112-129`). Den første gemmer rækken uden `mailed_at`.
Den finder personen med adressen, ellers partneren, ellers en ny placeholder (`Households/HouseholdInvitedPerson.cs:16-36`). Mailen
går ud uden en åben transaktion. Den anden tilbagekalder den gamle invitation og sætter `mailed_at` (`HouseholdInviteSending.cs:145-180`).
Bor adressens person i en anden husstand, slettes husstandens placeholder-partner i samme transaktion (`HouseholdInvitedPerson.cs:46-52,75-80`).
En afvist mail sletter rækken og en placeholder, sendingen tilføjede (`HouseholdInviteSending.cs:183-216`).

**Signup med token** lægger sagen og login på den inviterede person, og der oprettes ingen husstand (`OnboardingService.cs:58-62`).
Placeholderen sidder allerede i inviterens husstand, så accept bagefter er et 204 uden ændring. Confirm afviser, hvis ingen
invitation, der nævner personen, er live længere (`OnboardingService.cs:178-187`, `Households/HouseholdInviteSignup.cs:56-72`).

**Accept** låser begge husstande i id-rækkefølge, så invitationen og personen (`HouseholdInviteAcceptance.cs:73-103`). Personen
flyttes og bliver voksen på fuld tid. Den gamle husstand slettes, hvis ingen med login er tilbage, og dens placeholders og børn
slettes med den. De flyttes ikke (`HouseholdInviteAcceptance.cs:162-182`).

**Leave** nulstiller kalderens `household_id`, `is_child` og `is_part_time` (`HouseholdLeaving.cs:62-63`). Næste `GET /household`
provisionerer en ny husstand med én voksen.

### 2.6 Forholdet til `platform.person`

Husstanden ejer ingen personer. Den er kun et id, som `person.household_id` peger på. En voksen og et barn er samme række med
`is_child` som diskriminator. En placeholder er en person-række uden `auth_user_id`. Den, der logger ind, ejer sin række og sin
indkomst. Flytter man husstand, flytter rækken med alt på sig: navn, fødselsdato, job og indkomsthistorik.

Den samme tabel bærer onboardingens identitet. Det har to følger:

- Det unikke `lower(email)` gælder på tværs af husstande og signup. En placeholder med en adresse lukker den adresse for en
  almindelig signup (O4).
- Snapshottet er **kalder-relativt**. `IsSelf` er `member.Id == callerPersonId` (`HouseholdLookup.cs:148`), så "voksen 1" afhænger af,
  hvem der spørger.

### 2.7 Auth og samtykke

Session er nok til alt i modulet. Der er ingen rolle eller ejer: begge voksne med login har samme rettigheder over hele
husstanden, også over hinandens indkomst (`HouseholdPersonPatch.cs:53-56` låser kun e-mail og telefon). Skrivestierne tjekker
ikke, at kalderen er voksen (O2).

Modulet kender ikke til samtykke. Samtykke er `platform.consent_event` pr. person, skrevet af onboarding (`contact.consents` på
`create-account`) og af `PUT /person/consents/{type}`. Det læses kun som kalderen selv (`Infrastructure/Persistence/People/PersonRepository.cs:53-56`).
En placeholder har intet samtykke. En partner, der signer op via `POST /auth/signup/invite`, giver heller intet, fordi requesten kun
har `inviteToken` og `last_name` (`Api/Modules/Auth/Requests/SignUpWithInviteRequest.cs:11-24`). Den vej tæller partneren som
"ikke givet" for altid, indtil hen selv sætter samtykket i profilen.

## 3. Webben i dag

På integration kalder webben **kun** landing-opslaget og accept:

- `apps/web/src/features/household/household-invite.functions.ts:16-56` kalder `resolveHouseholdInvite` og `acceptHouseholdInvite`.
- `apps/web/src/routes/household/invite.tsx:13-29` er siden, mailens link lander på.
- `apps/web/src/lib/api/configure-transport.ts:28-30` lader landing-opslaget gå uden session.

Ingen kode på integration kalder `getHousehold`, link, unlink, `updateHouseholdPerson`, send, revoke, leave eller
`signupWithInvite`, og `create-account` sendes aldrig med `inviteToken`. **Onboarding og beregneren rører ikke husstanden**
(`apps/web/src/features/onboarding` nævner den ikke).

Husstandssiden findes på ikke-mergede branches. `origin/feat/PLAT-249-household-invite` (andreas-busk, 2026-10-07) kalder
`getHousehold`, link, unlink, leave, `updateHouseholdPerson`, send, revoke, accept og landing fra `/household`. Den kalder
intet fra onboarding.

Alle husstandens skrivninger kræver session. Onboardingen har først en session efter `confirm-account`. "Husstanden i onboarding",
som PLAT-651 venter på, kan altså kun være trin efter kontoen findes, og de skriver gennem link og `PATCH /person/{id}`.

## 4. Data mod HubSpot

### 4.1 Felt for felt

v4 lagde alt på **én kontakt**, leadets, og voksen 2 var properties på den kontakt
(`server/features/hubspot/mapping/mapOnboardingToContactProperties.ts:6-16,68-81`). En HubSpot-kontakt er én person, fundet på
e-mail (`HubSpotUpload/HubSpot/ContactWriteHandler.cs:22-28`). En husstand har op til to voksne med hver sin e-mail.

| v4-property | Hvad modulet har | Form | Hvilken person |
| --- | --- | --- | --- |
| `beregner_personer_i_husstanden` (select `1`, `2`) | Antal rækker med `is_child = false` i husstanden (`household.sql:40`), som `HouseholdSnapshot.Adults` (`Core/Modules/Household/HouseholdSnapshot.cs:6`) | Antal, 1 eller 2. Tæller placeholders uden navn | Husstanden. Samme tal for begge voksne |
| `beregner_personer_i_husstanden_born` (select `0`-`10`) | Rækker med `is_child = true` (`HouseholdSnapshot.cs:7`). "Under 18" må afledes: `IsEighteenOrAbove` er falsk uden fødselsdato (`HouseholdPersonSnapshot.cs:47`) | Antal. `is_child` er en rolle, ikke en alder, så et barn på 19 er stadig i `children` | Husstanden |
| `beregner_voksen_1_lon_for_skat` | `economy.gross_income_monthly` på seneste række (`household_economy.sql:20`, `HouseholdLookup.cs:151-155`) | `numeric(12,2)` i kr. pr. måned. `null` uden række | Den voksne, der er `IsSelf` |
| `beregner_voksen_1_lon_efter_skat` | `economy.net_income_monthly` (`household_economy.sql:21`) | Som brutto. **Bliver 0, når kun brutto sendes** (`HouseholdMembership.cs:77-78`, `Core/Modules/Household/EconomyPatch.cs:21-22` med 0 som "nuværende") | `IsSelf` |
| `beregner_voksen_2_lon_for_skat`, `beregner_voksen_2_lon_efter_skat` | Samme kolonner på den anden voksne | Som ovenfor. En placeholder uden tal har ingen række | Den voksne, der ikke er `IsSelf`. Kan være en placeholder, som voksen 1 har udfyldt, eller en partner med eget login |
| `beregner_indbetaler_til_faste_udgifter` | Intet | | |
| `beregner_voksen_1_nuvaerende_bank` | Intet. `platform.loan` har ingen långiver | | |
| `beregner_formaal_med_forloebet` | Ikke i modulet. `platform.goal` pr. person fra `create-account` (`Api/Modules/Onboarding/Requests/CreateAccountRequest.cs:29-31`) | | Personen, der oprettede kontoen |
| `beregner_{billan,su_lan,forbrugslan,tillaegslan,skattegaeld}_{1,2}_*` | Intet. `LoanInput.Category` er kun `realkredit` og `banklaan` (`Api/Modules/Onboarding/Requests/LoanInput.cs:24`) | | |

**Det, modulet har, men som `beregner_*` ikke har et felt til:** fødselsdato og afledt alder, jobtitel, ansættelsesdato og anciennitet,
voksen 2's navn, e-mail og telefon, hvert barns alder og deltid. PLAT-251 bad om netop dem som KK Playbook-felter. De findes som
**deal**-properties i gruppen `familie_&_husstand`: `voksen_1_alder`, `voksen_1_jobtitel`, `voksen_1_lon__for_skat_`,
`voksen_2_fornavn`, `partners_e_mail__c`, `partner_tlf__nr`, `personer_i_husstanden___born` og flere
(`docs/hubspotSync/retirement-candidates.md:621-646`, `docs/hubspotSync/deal-trace.md:3463-3480`). Workflowet `4677040352` opretter
partnerens kontakt ud fra `voksen_2_*` og `partners_e_mail__c` på dealen (`deal-trace.md:321`). Uploaden skriver kun kontakter.

### 4.2 Rettelser til §4.8

Linjehenvisningerne i §4.8.1 passer. Disse udsagn er forkerte eller mangler noget:

1. **Netto "som kunden selv har skrevet" (§4.8.1).** Netto er også 0, når kun brutto blev sendt. Med reglen "0 udeladt" forsvinder
   det, men et rigtigt netto på 0 kan ikke skelnes fra "ikke oplyst".
2. **"0 udeladt" mod "antal sendes fra den faktiske husstand" (§4.8.1 og rutinevalgene i §4.8.3).** De to regler kolliderer for
   børn. `0` er en option, og udelades den, bliver et gammelt `2` stående, når husstanden går fra to børn til ingen (HD4).
3. **"Marketing-samtykke: ja, serverside" (§4.8.2).** Kun for kalderen. En placeholder har intet samtykke, og en partner, der kom ind
   via `POST /auth/signup/invite`, har heller intet (§2.7).
4. **"`leave` og `invite/accept` sender ikke" (§4.8.3).** Også `POST /household/invite` ændrer husstanden uden et snapshot: den kan
   slette placeholder-partneren (§2.5). Accept kan slette den inviteredes gamle husstand med børn.
5. **"Webben skal kalde husstands-endpointsene i onboarding" (§4.8.2).** Kun efter `confirm-account`, fordi alt kræver session (§3).
   Epicens påstand om, at husstandsstørrelsen fanges i onboardingen, holder ikke i API'et (§1).
6. **Målet.** §4.8 nævner ikke, at PLAT-251 lovede KK Playbook-felterne på dealen, og at PLAT-251 er lukket uden dem (HD1).
7. **"Voksen 1 er `IsSelf`" (§4.8.3).** Har begge voksne login, får hver sin kontakt med sig selv som voksen 1, og de to kontakter
   viser byttede tal (HD2). Er kalderen et barn med login (O2), er ingen voksen `IsSelf`.

## 5. Hvad mangler, før vi kan sende

| # | Hul | Evidens |
| --- | --- | --- |
| G1 | **Ingen kilde** til bank, faste udgifter og forbrugsgæld. Formålet er ikke husstand | §4.1. H2, H4 og H6 står |
| G2 | **Øjeblikket er kun halvt.** Link, unlink og `PATCH /person/{id}` har snapshottet i hånden. Send, accept og leave ændrer husstanden og svarer 204. `create-account` giver altid én voksen og ingen børn | `HouseholdEndpoints.cs:66-167`, `OnboardingService.cs:61`. HD5 |
| G3 | **Samtykke pr. person.** `MarketingConsentGate` tager requestens `consents` (`Api/HubSpot/MarketingConsentGate.cs:10`). Ingen husstandsrequest har dem. Samtykket kan kun læses for kalderen, og en partner via invite-signup har intet | `PersonRepository.cs:53-56`, `SignUpWithInviteRequest.cs:11-24`. HD2 |
| G4 | **Hvis kontakt.** Snapshottet er kalder-relativt, og begge voksne kan skrive. Ingen kolonne siger, hvem der er "voksen 1" | `HouseholdLookup.cs:148`, `HouseholdMemberRules.cs:12-19`, `platform.household` har kun `id`. HD2 |
| G5 | **Partnerens persondata.** Voksen 1 skriver voksen 2's indkomst, navn, fødselsdato, e-mail og telefon. Adressen er ikke bevist, og partneren har ikke givet samtykke. Børns navne må aldrig sendes (PLAT-251), og intet håndhæver det i dag, fordi intet sendes | `Api/Modules/Person/Requests/HouseholdPersonWrite.cs:19-111`, `HouseholdMembership.cs:88-102`. HD3 |
| G6 | **Netto-estimatet.** Modulet gemmer kundens eget netto, og 0 betyder ofte "ikke oplyst". v4 estimerede netto ud fra brutto med 2026-satser for København | `shared/estimateNetMonthlySalary.ts:1-5` (167 linjer). H3 står |
| G7 | **Opdatering mod overskrivning.** En skrivning udelader blanke værdier, så den aldrig tømmer et felt. En voksen 2, der fjernes, en løn sat til 0 og et børneantal på 0 bliver alle stående med den gamle værdi. Om HubSpot tømmer et felt med `""`, er ikke målt i sandboxen | `HubSpotUpload/Writes/ContactProperties.cs:11-18`, `docs/api/shared/hubspot-upload.md:54-55`. HD4 |
| G8 | **En husstandsskrivning kan oprette kontakten.** Søgningen på e-mail giver create, når kontakten mangler. Det sker for en kunde, der først gav marketing-samtykke senere i profilen (`PUT /person/consents` skriver intet til HubSpot), og efter et e-mailskifte (T3). Med `konverteringspunkt__c` sat (René om H5) kan det starte prod-workflowene | `ContactWriteHandler.cs:28`, `MarketingConsentGate.cs:8` |
| G9 | **Ingen webkalder.** Ingen kode på integration kalder husstandens skrivninger. PLAT-651 kan kun testes med Bruno på et preview, indtil frontend-branchen er merget | §3 |
| G10 | **Målfelterne er uafklarede.** `beregner_*` på kontakten eller KK Playbook på dealen. Uploaden har ingen deal-skrivning | §4.1. HD1 |

## 6. Observationer

Fejl og designproblemer i modulet selv. Ingen af dem blokerer de værdier, PLAT-651 sender, men O1, O2 og O4 kan nå en kunde.

| # | Observation | Evidens |
| --- | --- | --- |
| O1 | **Link med kun netto giver 500.** `EconomyWrite` tjekker netto mod brutto kun, når begge sendes. Link skriver brutto som 0, og `economy_net_within_gross` afviser. `LinkAsync` oversætter kun unik-overtrædelser, så check-fejlen bliver `500 internal_error` og en Sentry-issue. `PATCH /person/{id}` har oversættelsen. **Læst, ikke kørt.** Ingen integrationstest linker med indkomst | `EconomyWrite.cs:66-68`, `HouseholdMembership.cs:27-37,77-78`, `HouseholdMemberPatching.cs:31-35`, `household_economy.sql:26-27` |
| O2 | **Skrivestierne tjekker ikke, at kalderen er voksen.** Opslaget tager husstanden for enhver person med kalderens login, også et barn. Link, unlink, patch, revoke og sends opslag bruger det. Læsestien beskytter forældrene (`current_household_id()` er kun for voksne), skrivestien gør ikke. Kendt for revoke: testen er skippet med "BUG" | `HouseholdMemberRules.cs:12-19`, `HouseholdInviteSending.cs:225-230`, `tests/FinoboPlatform.IntegrationTests/Modules/Household/HouseholdInviteSendTests.cs:317` |
| O3 | **En invitation kan pege på et barns række, og accept gør barnet voksen.** Send finder enhver person med adressen. Accept kalder `MarkFullTimeAdult`. Testen er skippet med "BUG". Jira PLAT-577 er Done, og ingen commit nævner PLAT-577. Det er også vejen til et barn med login (O2) | `HouseholdInvitedPerson.cs:23,46,66-72`, `HouseholdInviteAcceptance.cs:62`, `tests/.../HouseholdInviteAcceptTests.cs:276` |
| O4 | **En adresse kan optages.** Link og patch lægger enhver adresse på en placeholder uden mail og uden rate limit. Ejeren af adressen får derefter 400 ved en almindelig signup, fordi rækken ikke har login. Dokumenteret som tilsigtet, men det lader enhver kunde spærre en fremmed adresse | `HouseholdPersonWrite.cs:67-74`, `HouseholdMembership.cs:100`, `OnboardingService.cs:161-168`, `Core/Modules/Onboarding/Registration/ExistingPerson.cs:29-32`, `docs/api/modules/household.md:249-254` |
| O5 | **Fem-dages-reglen er ikke koblet på.** `IncomeCorrectionWindow` og `EconomySnapshot.CorrectionOf` har kun en unit-test som kalder. Patch tilføjer altid en ny række, når tallene ændres, så hver gemning bliver historik. README og migrationen siger, at en ændring inden for 5 dage retter seneste række | `PersonFieldRules.cs:45`, `Core/Modules/Person/EconomySnapshot.cs:55-71`, `HouseholdMemberPatching.cs:105-126`, `tests/FinoboPlatform.UnitTests/Modules/Person/EconomySnapshotTests.cs:61`, `plans/household/README.md:11`, `household_economy.sql:8-10` |
| O6 | **Provisioneringens antal har ingen kalder.** `CreateAsync(adults, children)` klemmer og indsætter placeholders, men alle produktionskald sender 1 og 0. Kun tests bruger andre tal | `Households/HouseholdProvisioning.cs:67-87`, `OnboardingService.cs:61`, `HouseholdService.cs:46`, `Registration.cs:142`, `tests/.../HouseholdProvisioningTests.cs:103` |
| O7 | **Generisk port med én implementering.** `IInvite<TDraft>` findes, "so a second invite brings its own type". Der er ingen anden invitation | `Core/Invites/Interfaces/IInvite.cs:3-9` |
| O8 | **Reglerne bor i adapteren.** Loft, invitationsregler, accept-sammenlægning og leave-reglen er i Infrastructure. Grunden er låsen: reglerne skal læse under `FOR UPDATE`. Prisen er, at Core ikke ser dem, og at kun Postgres-tests kan pinne dem. `HouseholdPersonPatch.GuardAgainst` er den eneste regel i Core | `HouseholdInviteSending.cs:246-266`, `HouseholdMemberRules.cs:23-39`, `HouseholdLeaving.cs:53-60`, `HouseholdInviteAcceptance.cs:162-182`, `HouseholdPersonPatch.cs:36-57` |
| O9 | **Send sletter placeholder-partneren ved afsendelse.** Bor den inviterede i en anden husstand, slettes partneren, som voksen 1 har udfyldt (navn, indkomst), allerede når mailen er leveret. Også hvis invitationen aldrig accepteres | `HouseholdInvitedPerson.cs:50,75-80`, `household.md:237-241` |
| O10 | **Accept læser den inviteredes husstand før låsen.** Flytter personen imellem, kan den husstand, der slettes, være en, der ikke er låst. Sjælden | `HouseholdInviteAcceptance.cs:86-95` |
| O11 | **Alder regnes i UTC og uden `TimeProvider`.** Resten af modulet bruger `TimeProvider` | `HouseholdSnapshot.cs:30` |
| O12 | **Logning er ren.** `DbFailure` logger kun SQLSTATE, `MessageText` og hint, aldrig `Detail`. Skabelonerne bærer kun interne id'er, ingen e-mail, navne eller beløb | `Infrastructure/Persistence/DbFailure.cs:42-48`, `Households/HouseholdLogging.cs` |
| O13 | **Dokumentationen er bagud.** `household.md` beskriver telefon-guarden, som er væk, og linker til `../cross-cutting/rate-limiting.md`, som ikke findes. Dens ER-diagram viser højst én invitation pr. husstand, men tabellen holder historikken. Kodekommentarer peger på `apps/api/docs/...`. Migrationen siger både "not a SECURITY DEFINER RPC" og "Writes are SECURITY DEFINER RPCs" og nævner `AttachSignupInviteeAsync`, som ikke findes. `apps/api/AGENTS.md` mangler `household` i modullisten. `plans/household/README.md` peger på `supabase/migrations/` | `household.md:10,141,191-195,262-264`, `HouseholdEndpoints.cs:16`, `HouseholdRepository.cs:14`, `HouseholdModuleStartup.cs:33`, `household.sql:11,102-103`, `person_email_unique_index.sql:6`, `apps/api/AGENTS.md:6-7`, `plans/household/README.md:36-41` |
| O14 | **En tredje skippet BUG-test** i onboarding: en token-signup afviser kalderens egen forladte signup på adressen i stedet for at erstatte den | `tests/FinoboPlatform.IntegrationTests/Modules/Onboarding/OnboardingCreateAccountInviteTests.cs:193` |

## 7. Spørgsmål til René

Ingen HD erstatter et H-spørgsmål. **H1** står: HD5 udvider øjeblikket, og HD2 afgør, hvis kontakt H1 skriver til. **H2** står
uændret, fordi modulet ikke har nogen af de tre. **H3** står med ny evidens: netto er 0, når kun brutto sendes. **H4** og **H6**
står, fordi formålet ikke er husstand. **H5** er besvaret af dig 2026-10-21: `konverteringspunkt__c` må altid sættes.

| # | Spørgsmål | Evidens | Muligheder | Beslutning |
| --- | --- | --- | --- | --- |
| HD1 | Hvilke HubSpot-felter skal husstanden ende i: v4's `beregner_*` på kontakten eller KK Playbook-felterne på dealen? | PLAT-251's AC lover "HubSpot KK Playbook fields" og `personer_i_husstanden___born`, og PLAT-251 er Done uden dem (`plans/household/README.md:17` lagde HubSpot uden for). KK-felterne er deal-properties i `familie_&_husstand`, udfyldt af kundecentret i playbooks (`retirement-candidates.md:621-646`). Workflow `4677040352` opretter partnerens kontakt ud fra dealens `voksen_2_*` (`deal-trace.md:321`). Uploaden skriver kun kontakter (`ContactWriteHandler.cs:22-28`). Alder, jobtitel og voksen 2's navn har intet `beregner_*`-felt | **a** kun `beregner_*` på kontakten, som §4.8. PLAT-251's HubSpot-AC flyttes til en ny opgave eller lukkes. **b** `beregner_*` nu, og KK-felterne på dealen som egen opgave senere: en deal-skrivning i uploaden (find dealen via kontaktens association), som ikke findes i dag. **c** kun KK-felterne: uploaden får deal-skrivningen før PLAT-651 | |
| HD2 | Hvis kontakt får husstanden, når husstanden har to voksne med login? | HubSpot finder kontakten på e-mail. Snapshottet er kalder-relativt (`HouseholdLookup.cs:148`), og begge voksne kan skrive samme husstand (`HouseholdMemberRules.cs:12-19`). Samtykke kan kun læses for kalderen (`PersonRepository.cs:53-56`). En partner via `POST /auth/signup/invite` har intet samtykke (`SignUpWithInviteRequest.cs:11-24`). Husstanden har ingen ejer-kolonne | **a** kun kalderens kontakt, med kalderen som voksen 1, som §4.8. Partnerens kontakt rettes kun, når partneren selv skriver, og de to kontakter kan vise byttede tal. **b** begge voksnes kontakter ved hver skrivning, hver med sig selv som voksen 1: en ny backend-læsning af den andens e-mail og samtykke. **c** altid den voksne, der oprettede husstanden (ældste `created_at` med login), som voksen 1, uanset hvem der skriver | |
| HD3 | Må voksen 2's data stå på voksen 1's kontakt? | Voksen 1 skriver voksen 2's indkomst, navn, fødselsdato, e-mail og telefon (`HouseholdPersonWrite.cs:19-111`). Adressen er ikke bevist, og voksen 2 har ikke givet samtykke. v4 lagde voksen 2's løn på leadets kontakt (`mapOnboardingToContactProperties.ts:74-81`). Børns navne må aldrig sendes (PLAT-251) | **a** som v4: kun voksen 2's løn som tal på voksen 1's kontakt, intet navn, ingen e-mail. **b** intet om voksen 2, før voksen 2 har eget login og eget marketing-samtykke. **c** også navn og e-mail, så workflowet kan oprette partnerens kontakt: kræver HD1 b eller c | |
| HD4 | Hvad sker der i HubSpot, når en husstandsværdi forsvinder? | En skrivning udelader blanke værdier og tømmer aldrig et felt (`ContactProperties.cs:11-18`, `hubspot-upload.md:54-55`). §4.5.3 udelader 0. Unlink sletter personen og indkomsten (`HouseholdMembership.cs:135`), så `beregner_voksen_2_*` bliver stående. Børn `0` er en option, og løn 0 er et rigtigt svar. Om HubSpot tømmer med `""`, er ikke målt | **a** tøm aldrig, som i dag: voksen 2's løn og et gammelt børneantal bliver stående. **b** husstandsskrivningen sender alle sine nøgler hver gang og tømmer en manglende værdi med `""`, kun for husstandens nøgler. **c** send altid antallene, også `0`, men tøm aldrig lønfelter | |
| HD5 | Skal accept, leave og send også skrive til HubSpot? | De svarer 204 uden snapshot (`HouseholdEndpoints.cs:97-167`). Accept flytter voksen 2 ind og kan slette den inviteredes gamle husstand med børn (`HouseholdInviteAcceptance.cs:55-67,162-182`). Send kan slette placeholder-partneren (`HouseholdInvitedPerson.cs:50,75-80`). Leave fjerner en voksen, og den tilbageblevne er ikke kalderen (`HouseholdLeaving.cs:62`). §4.8.3 lod dem være | **a** som §4.8.3: ingen skrivning. HubSpot er forældet til næste link, unlink eller patch. **b** accept og send skriver kalderens kontakt efter en ny læsning af husstanden. Leave skriver ikke. **c** alle tre, og ved leave også den tilbageblevne voksnes kontakt: kræver HD2 b | |
| HD6 | Hvornår og hvor rettes modulets fejl? | O1 er en 500 på en klientfejl. O2 og O3 lader et barn få login og skrive i forældrenes husstand, og to af testene er skippet med "BUG". PLAT-577 er Done trods den skippede test. O4 spærrer en adresse. O5 gør hver gemning til historik. Ingen af dem ændrer de værdier, PLAT-651 sender. PLAT-249 er Ready for Review | **a** egne bugs under PLAT-249 nu, og PLAT-651 venter ikke på dem. **b** PLAT-651 venter, til O1-O4 er rettet. **c** kun O1 og O2 rettes nu, resten noteres | |

---

Ikke gjort: ingen test er kørt, og intet i HubSpot er læst. O1 og påstanden om `""` i HD4 hviler på læsning. De ikke-mergede
frontend-branches er kun grep'et for API-kald.
