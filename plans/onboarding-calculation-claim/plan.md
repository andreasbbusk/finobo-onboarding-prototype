# Onboarding-beregning: flyt, gem og claim

Jira: PLAT-737, PLAT-738, PLAT-739 (under PLAT-596). Kædet oven på PR #636 (PLAT-632).

## Hvorfor

`POST /calculators/refinancing/public` er et onboarding-trin med et calculator-navn. Det kræver
onboardingens telefonbevis, tager onboarding-typer (`email`, `consents`, `property`) og skriver til
HubSpot under marketing-samtykke, præcis som `/onboarding/lead` og `/onboarding/economic-check`.
Samtidig gemmer det intet, så vi selv mangler historikken. Den gemmes først ved
`POST /onboarding/create-account`, som skriver hele sagen igen.

## Beslutninger (René, 2026-10-29)

| # | Spørgsmål | Beslutning |
|---|---|---|
| 1 | Hvordan finder `create-account` sagen fra samme flow? | Beregningstrinnet returnerer et id, som `create-account` claimer |
| 2 | Senere tilmelding med samme email | Emailen fjernes fra den gamle person-række, så der kan oprettes en ny person. Historikken bliver i databasen. Data kan kun claimes gennem onboarding-flowet |
| 3 | Gemmes data uden konto? | Ja, anonymt, hvis kunden ikke opretter en bruger. Samtykker gemmes først ved create-account; for kunder uden konto ligger de kun i HubSpot |
| 4 | Hvem læser historikken? | Ingen endnu. Den skal ligge i databasen, så alt er samlet dér |
| 5 | Invitationer | Uden for scope nu |
| A | Email på sagen ved marketing-samtykke? | Nej. Persondata venter til `create-account` |
| B | Tidsgrænse for claim | Kun inden for telefonbevisets levetid (én time, `OtpPolicy.PhoneVerifiedTtl`). Claim-nøgler må ikke leve for evigt |
| C | Invitationer, når `create-account` ikke længere tager sagen | Afvis `inviteToken` sammen med `caseId` for nu. Tages op, når invitationer implementeres |

## Flowet bagefter

```mermaid
sequenceDiagram
    autonumber
    participant W as apps/web
    participant O as POST /onboarding/calculate
    participant C as POST /onboarding/create-account
    participant DB as Postgres
    participant H as HubSpot
    W->>O: sag, email, samtykker (telefonbevis)
    O->>DB: anonym person + ejendom, mål, lån, beregning
    O->>H: beregningen, kun med marketing-samtykke
    O-->>W: tal + caseId
    W->>C: kontakt + caseId (telefonbevis)
    C->>DB: claim sagen, sæt kontakt på personen
    C-->>W: flowId, koden mailes
```

## Slice 1: flyt endpointet (PLAT-737)

- `POST /calculators/refinancing/public` bliver til `POST /onboarding/calculate`, operation
  `calculateRefinancing`, typerne `CalculateRefinancingRequest` og `CalculateRefinancingResponse`. Stien er et
  verbum som `/address/enrich`, `/meetings/book` og `/onboarding/create-account`, og operationen følger
  samme mønster (`enrichAddress`, `bookMeeting`).
- Ingen ændring i adfærden: samme telefonbevis, samme rate limit, samme HubSpot-skrivning og samme
  svar.
- `POST /calculators/refinancing` (med login) bliver, hvor den er.
- Contract, `openapi.json`, Bruno og docs følger med. Labelen `contract-breaking-change` kræves.
- Web kalder ikke endpointet på `staging`. Stien i `configure-transport.ts` bliver død og fjernes i
  en frontend-subtask.

## Slice 2: gem sagen (PLAT-738)

- Beregningstrinnet opretter en person uden login, email, telefon og navn. Alle fire kolonner er
  nullable, og det unikke email-indeks tillader flere null. Ejendom, mål, lån og beregningen skrives
  med de writes, `create-account` bruger i dag. Der skal ikke laves en ny tabel.
- Svaret får `caseId`: id'et på den anonyme person, som sagen hænger på. Koden kalder den allerede
  "the pre-account case". Id'et er en bearer-nøgle til sagen: tilfældigt UUID, og det må aldrig logges.
- Personen får en ny nullable kolonne, `claim_expires_at`, sat til udløbet på det telefonbevis,
  beregningen blev kaldt med. Det er en ny kolonne og ikke en ny tabel.
- Beregningen køres én gang. Den kørsel, der gemmes, er den, svaret bygges på.
- Ejendommen gemmes med den værdi og kilde, beregningen brugte (`propertyValue` og `valueSource`), ikke
  med ejendommens eget `estimatedValue`. Den gemte vurdering er altså den, kørslen tog.
- Fejler en af de writes, der gemmer sagen, svarer endpointet 500. Fejler gemningen af beregningen,
  svarer det 200 med `persisted: false`. Begge dele er som i `create-account`. En fejlet gemning må
  ikke koste HubSpot-skrivningen, så den sker først som i dag.
- Rate limit og telefonbevis er uændrede.
- "Anonymt" er ikke anonymt efter GDPR, så længe adressen og lånene er med. Det er persondata uden
  kontaktoplysninger, og privatlivspolitikken skal dække det. Hvor længe uclaimede sager gemmes, er en
  forretningsbeslutning. Der bygges ikke et oprydningsjob nu.

## Slice 3: claim ved create-account (PLAT-739)

- `create-account` tager `caseId` og kontaktoplysninger. Den finder den anonyme person, sætter
  email, telefon, navne og samtykker på den og starter registreringen som i dag. Ejendom, lån og mål
  forsvinder fra requesten. Det er en breaking change, og web skal følge med i en frontend-subtask.
- Claim kræver en person uden login og email, hvor `claim_expires_at` ligger i fremtiden. Claimet
  rydder `claim_expires_at`, så id'et kun virker én gang. Et ukendt, udløbet eller allerede claimet id
  afvises med 400.
- `inviteToken` sammen med `caseId` afvises med 400, indtil invitationer bliver implementeret.
- Senere tilmelding med samme email: hvor koden i dag sletter en opgiven tilmelding fra samme telefon
  (`ExistingPerson.IsAbandonedSignupFrom`, `DeleteAbandonedAsync`), fjerner den i stedet emailen fra
  rækken og opretter en ny person. Samme email fra et andet nummer afvises som i dag.
