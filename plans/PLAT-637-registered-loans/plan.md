# PLAT-637: Returnér de tinglyste lån med adresseopslaget

Status 2026-10-30: alle spørgsmål er besvaret (svar 4 og 6 blev ændret samme dag), og René
har givet go på opdelingen og på sub-task A. A starter, når #591, #621 og #648 er merget.

## 1. Opgaven kort

`POST /address/enrich` kalder allerede `GET /v2/bolig/{slug}` hos Råd til Bolig (RTB), og
svaret indeholder ejendommens tinglyste lån (`loans[]`). Vi smider dem væk. Opgaven er at
læse dem og returnere dem som `registeredLoans`, mappet til felterne i vores `LoanInput`, så
Gæld-trinnet kan vise brugerens lån til bekræftelse i stedet for at bede om dem.

## 2. Hvad koden gør i dag

- `HousingQueryV2` binder kun ejendomsfelterne. `loans[]`, `total_registered_debt` og
  `debt_to_respect` bliver aldrig læst (`docs/api/reference/raadtilbolig.md` siger det samme).
- Svaret er `{ property }`, og `property` er det, klienten sender tilbage i create-account.
- Svaret caches i `platform.property_enrichment_cache`: én række pr. adresse, 180 dage, delt
  på tværs af brugere. Onboarding-beregningen læser også ejendommen gennem `AddressService.EnrichAsync`
  (`PropertyFactsAsync` i `OnboardingEndpoints`) og er afhængig af, at cachen sparer RTB-kaldet.
- `PiiRedaction` scrubber allerede `remainingdebt` og `interestrate`. `registeredloans` og
  `lender` mangler.
- Vi har ingen optaget `/v2/bolig`-svar med lån. Begge fixtures har `loans: []`.
- Vores egen RTB-reference siger, at to observerede lån er uenige om, hvad `interest_rate`
  betyder. Trin 0 viser, at ingen af dem er inkl. bidrag (§3, fund 2 og 4).
- PLAT-706 (mmm, 27/10) nåede frem til de samme åbne spørgsmål. Spørgsmål 1, 2 og 4 nedenfor
  er hans 3, 2 og 4.

## 3. Trin 0: målingen

Den 30/10 slog jeg de 25 nyeste vundne deals i HubSpot prod op i RTB `/v2/bolig`. Det var
deals med realkreditlån, rente og adresse, vundet mellem 12. og 28. oktober. Rådgiverens tal
i HubSpot er facit, men de er ikke helt de samme som RTB's. De 25 ejendomme havde 62 lån i alt.
De rå svar ligger kun lokalt hos mig, fordi de indeholder adresser. Hemmeligheden blev hentet
fra dev-Key Vault uden at blive printet eller gemt.

Mange af ejendommene har allerede fået det nye lån tinglyst nogle dage før dealen blev vundet,
og det gamle lån står der stadig ved siden af. Sammenligningen er lavet mod det gamle lån, som
rådgiveren har registreret.

1. **Alle lån kommer med**, op til fem pr. ejendom. Banklån kommer som `"Bank lån"`.
2. **`interest_rate` er ekskl. bidrag.** På 7 fastforrentede lån er `interest_rate` lig med
   rådgiverens rente (4,0, 5,0 og 9,0) og lig med `registered_interest_rate`, og bidraget står
   for sig i `contribution_rate`. Renten inkl. bidrag er altså `interest_rate + contribution_rate`,
   som opgaven siger. Det afgør spørgsmål 2.
3. **RTB's bidrag er for lavt.** På 6 af 6 fastforrentede lån er det 0,09–0,57 point lavere
   end rådgiverens (fx 0,23 mod 0,80). Den samlede rente bliver derfor for lav.
4. **Variable lån:**
   - CITA6 (3 lån): `interest_rate` er CITA plus `margin` og ligger tæt på rådgiverens rente
     (2,51 mod 2,48, 2,53 mod 2,60, 2,46 mod 2,00). `registered_interest_rate` er renten
     fra tinglysningen (0,57, −0,32, 0,14) og kan ikke bruges.
   - `Variabelt` (F-lån, 5 lån): `interest_rate` ligner RTB's markedsrente for lånets
     refinansieringsdato. Begge lån med januar 2027 har 2,43, og begge med juli 2027 har 2,80.
     Den afviger 0,2–1,5 point fra rådgiverens rente på alle 5. Rådgiverens rente svarer til
     `registered_interest_rate` på 3 af 5 (2,70 mod 2,72, 3,09 mod 3,06, 3,70 mod 3,70), men
     ikke på et lån tinglyst i 2021 (−0,16 mod 2,97) eller på et F1 (3,31 mod 3,95).
   - RTB siger aldrig F1, F3 eller F5. På alle 62 lån var `loan_variant` en af `Fastforrentet` (12),
     `Variabelt` (25), `CITA6` (7), `CIBOR3` (7), `nationalbankensDiskonto` (5) og
     `nationalbankensIndskudsbevisrente` (6). Rådgiverne kalder CITA6-lånene "F-kort".
5. **`remaining_loan_term` er i år**, med brøker som 25,75. På 14 lån passer den med
   rådgiverens løbetid inden for et halvt år. RTB regner med 30 år fra lånets dato.
6. **Restgælden er RTB's antagelse.** RTB regner med 10 års afdragsfrihed fra lånets dato på
   hvert realkreditlån (`remaining_interest_only_terms` er 10 minus lånets alder). Derfor er
   `principal_balance` lig med hovedstolen på alle lån under 10 år. Det passer på de
   afdragsfri lån. På 5 fastforrentede lån med afdrag er RTB's restgæld 4–11 % højere end
   rådgiverens.
7. **En løbetid på 0 forekommer.** 7 af de 25 ejendomme har et lån med `remaining_loan_term` 0.
   Alle 7 er `"Bank lån"` tinglyst mellem 1978 og 2015 med `principal_balance` null eller 0, og
   to af "långiverne" er ejerforeninger. Det er gamle pantebreve, ikke gæld.
8. **Bankrenterne er RTB's antagelse:** 12,1, 11,1 og 17,1 er en referencerente plus en fast
   margin på 10, 9 eller 15 point.

## 4. Spørgsmål 1–8: dine svar

### 1. Må lånene ligge på et anonymt endpoint?

**Beslutning (René, 30/10):** a. Lånene returneres på `/address/enrich`.

### 2. Hvilken rente er "inkl. bidrag"?

**Beslutning (René, 30/10):** c, afgjort af trin 0: `interest_rate + contribution_rate`
(§3, fund 2). Spørgsmål 10 afgør, hvilket rentefelt F-lånene bruger.

### 3. Hvor i svaret skal lånene ligge?

**Beslutning (René, 30/10):** a. `{ property, registeredLoans }`.

### 4. Lånene ligger 180 dage i den delte cache

**Beslutning (René, 30/10, ændret samme dag):** lånene caches i 30 dage.

Hvad det betyder i koden: lånene og ejendommen kommer i samme RTB-kald og gemmes i samme
cache-række. Hele rækken lever 30 dage i stedet for 180 (mit valg, se nedenfor). Rækkens
gemte form får lånene med, så de gamle rækker uden lån bliver en miss og hentes igen af sig
selv. Onboarding-beregningen læser stadig ejendommen fra cachen.

### 5. Hvordan markerer vi "Estimeret"?

**Beslutning (René, 30/10):** a. Det står i feltbeskrivelsen i skemaet, og web viser altid
"Estimeret". Spørgsmål 11 afgør, hvilke felter det gælder.

### 6. Restløbetid, der runder til 0 eller over 50 år

**Beslutning (René, 30/10, ændret samme dag):** 0 sendes som 0. Over 50 sendes 30. En negativ
løbetid ligger også udenfor og sendes som 30.

Konsekvens: `registeredLoans` tillader en restløbetid på 0–50, mens `LoanInput` kræver 1–50.
Brugeren skal derfor rette et forudfyldt 0, før beregningen tager imod lånet. Efter svar 9 er
der intet lån med løbetid 0 tilbage blandt de 25 ejendomme.

### 7. Hvem kører trin 0?

**Beslutning (René, 30/10):** a, jeg. Gjort den 30/10 (§3).

### 8. Hvem får frontend-sub-tasken (C)?

**Beslutning (René, 30/10):** Andreas.

## 4b. Nye spørgsmål fra trin 0

Beslutningsfeltet er tomt med vilje. Min anbefaling står under hvert spørgsmål.

### 9. Gamle pantebreve uden restgæld (§3, fund 7)

| | Valg | Konsekvens |
| --- | --- | --- |
| a | Tag dem med, med ukendt restgæld | Brugeren ser fx et banklån fra 1983 på 10.000 kr. hos ejerforeningen og skal selv slette det. |
| b | Udelad lån, hvor `principal_balance` er null eller 0 | Alle 7 forsvinder. |

Anbefaling: b.

**Beslutning (René, 30/10):** b.

### 10. Hvilken rente skal et F-lån (`Variabelt`) have? (§3, fund 4)

| | Valg | Konsekvens |
| --- | --- | --- |
| a | `interest_rate` | RTB's aktuelle skøn, og samme felt som på faste lån og CITA-lån. Den afveg 0,2–1,5 point fra rådgiverens rente på alle 5. |
| b | `registered_interest_rate` | Rådgiverens rente på 3 af 5, men det er renten fra tinglysningen, og den er forkert, så snart lånet er refinansieret siden: −0,16 på et lån fra 2021. Vi kan ikke se, om det er sket. |

Anbefaling: a, med renten markeret som estimeret (spørgsmål 11).

**Beslutning (René, 30/10):** a.

### 11. Hvilke felter er "Estimeret"?

Svar 5 og opgaven siger restgæld og restløbetid. Målingen viser, at renten også er et skøn:
bidraget er for lavt på 6 af 6 lån (fund 3), F-lånets rente er en markedsrente (fund 4), og
bankrenten er en antagelse (fund 8).

| | Valg | Konsekvens |
| --- | --- | --- |
| a | Restgæld og restløbetid, som opgaven siger | Renten bliver vist som et sikkert tal, men den er typisk 0,1–0,6 point for lav. |
| b | Også renten | Tre af de fire felter i A er markeret som estimeret. Kun kategorien er sikker. |

Sådan foregår det: API'et sender intet ekstra felt (svar 5). Listen bestemmer to ting:
hvilke feltbeskrivelser i skemaet der siger "estimeret", og hvilke felter web altid viser
mærket "Estimeret" ved i Gæld-trinnet (sub-task C).

```
Realkreditlån
Restgæld       1.500.000 kr.   Estimeret
Rente          4,38 %          Estimeret    ← kun ved b
Restløbetid    26 år           Estimeret
```

Anbefaling: b.

**Beslutning (René, 30/10):** b. Restgæld, rente og restløbetid er estimeret.

### 12. Afdrag og F-variant i sub-task B (§3, fund 4 og 6)

| | Valg | Konsekvens |
| --- | --- | --- |
| a | Som planlagt: `repayment` læses ud fra afdragsfriheden, og varianten ud fra `loan_variant` | `repayment` bliver "afdragsfri" på stort set alle lån under 10 år, også dem med afdrag. `variableSubtype` er næsten altid ukendt. |
| b | Drop `repayment`, map kun `CITA6` til `FKort`, og byg resten af B som planlagt (rentetype, refinansieringsdato, långiver) | B bliver mindre. Brugeren udfylder selv afdrag og F-variant. |

Anbefaling: b.

**Beslutning (René, 30/10):** b.

### Det, jeg selv har valgt (sig til, hvis du er uenig)

- Hele cache-rækken lever 30 dage, også ejendommen (svar 4). Med to levetider i én række skulle
  rækken have en udløbstid mere og koden en vej mere. De ekstra RTB-kald kommer kun for en
  adresse, der slås op igen efter mere end 30 dage.
- Et felt, RTB ikke sender, bliver `null`. Lån med ukendt `loan_type` og lån uden restgæld
  (svar 9) udelades.
- `"Realkredit lån"` bliver realkredit og `"Bank lån"` bliver banklån. RTB kalder to lån hos
  Nordea Kredit for `"Bank lån"`, og vi følger RTB.
- Restløbetiden rundes til hele år (25,75 bliver 26).
- Mangler `contribution_rate`, er renten `null`, så en rente uden bidrag aldrig vises, som om den
  var inkl. bidrag.
- Renten rundes til 2 decimaler (midtpunkt væk fra nul), så RTB's afrundingsstøj ikke sendes videre.
- Cache-tabellen kan ikke længere læses af rollen `authenticated`, fordi den nu indeholder lån. Kun
  backend læser og skriver den.
- `total_registered_debt`, `debt_to_respect` og `is_existing` bliver ikke læst: intet kalder dem.
- Andre lånetyper end realkredit og banklån er PLAT-616's.
- Ingen `current-loan-rate`-kald, ingen ændringer i `apps/web`.

## 5. Opdeling

Model A fra `stacked-pull-requests`:

```
staging
 └── integration/PLAT-637-registered-loans      ship PR → staging (merge commit)
      └── feat/PLAT-755-registered-loans         sub-task A → integration (squash)
           └── feat/PLAT-756-loan-details        sub-task B, kædet på A
```

B bygger videre på A's model, så de er kædet. C (frontend) starter fra `staging`, når ship-PR'en
er merget.

### Sub-task A (PLAT-755): Return registered mortgage and bank loans on address enrichment

Det mindste, der kan forudfylde et lån.

- `HousingQueryV2` binder `loans[]` (`loan_type`, `principal_balance`, `interest_rate`,
  `contribution_rate`, `remaining_loan_term`).
- Mapperen giver `category`, `remainingDebt`, `interestRate` (`interest_rate +
  contribution_rate`, også på F-lån, svar 10) og `remainingTermYears` (rundet til hele år, 0
  forbliver 0, over 50 bliver 30, svar 6). Lån med ukendt `loan_type` og lån, hvor
  `principal_balance` er null eller 0, udelades (svar 9).
- Core: `RegisteredLoan`. Provideren returnerer ejendommen og lånene, og cache-rækken gemmer
  begge i 30 dage (svar 4). Onboarding-beregningen læser stadig ejendommen fra cachen.
- API: `{ property, registeredLoans }`. Feltbeskrivelserne siger "estimeret" på de felter,
  spørgsmål 11 vælger.
- `PiiRedaction`: `registeredloans`.
- Tests: anonymiserede fixtures fra trin 0 (fastforrentet, CITA6, `Variabelt`, banklån,
  gammelt pantebrev uden restgæld, ingen lån) og unit tests på mappingen. Dertil en test af,
  at en gammel cache-række uden lån er en miss, og at den nye levetid er 30 dage. Dertil kontrakttest, Bruno `Enrich address.bru`, `docs/api/modules/address.md`,
  `docs/api/reference/raadtilbolig.md` (afsnittet om de to lån og RTB-spørgsmål 6 rettes efter
  §3), `openapi.json` og de genererede kontrakter.
- Skøn: ca. 500 linjer uden genererede filer.

### Sub-task B (PLAT-756): Return rate type, refinancing date and lender

Udvider A's model (svar 12: b).

- `rateType`, `refinancingDate` og `lender` (nyt, kun til visning). `CITA6` bliver
  `variableSubtype` `FKort`. Alle andre varianter giver ingen `variableSubtype`, og `repayment`
  bliver ikke sendt.
- `PiiRedaction`: `lender`.
- Unit tests: fast, CITA6 og `Variabelt`. Bruno og docs.
- B skal have en anonymiseret CITA6-fixture (fra `w03-bolig.json`) til mappingen CITA6→FKort. A har
  kun fastforrentet og `Variabelt`.
- Skøn: ca. 200–300 linjer.

### Sub-task C (frontend): Prefill the Gæld step from registered loans

Ikke vores at bygge. Forudfyld Gæld-trinnet fra `registeredLoans` og vis "Estimeret" på de
felter, spørgsmål 11 vælger. Sendes til frontend som Subtask under PLAT-637, tildelt Andreas.

## 6. Når du har godkendt

1. Du svarer på spørgsmål 11 og giver go på opdelingen.
2. Jeg opdaterer PLAT-637's beskrivelse med svarene og opretter A og B (tildelt dig) og C
   (tildelt Andreas) som Subtasks under PLAT-637.
3. Integration-branchen synkroniseres med `staging`, planen pushes, og ship-PR'en åbnes som draft.
4. A bygges af en Opus-implementer, når du har givet go til den. Den får de rå svar fra trin 0
   og anonymiserer dem selv til fixtures. B følger, når A er reviewet.
