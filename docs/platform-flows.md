# Platformens flows trin for trin

**Skrevet:** 25. september 2026 · **Gælder for:** `dev` og `staging`, som de kører i dag · **Målgruppe:** holdet, til gennemgang på tavlen

Dette dokument hører sammen med [platform-oversigt.md](platform-oversigt.md). Oversigten
fortæller, hvad kunden oplever, og hvad der sker bag ved. Her er hvert flow tegnet op, så man
kan se, hvilke tjenester der kaldes, i hvilken rækkefølge, og hvem der ejer dem. Brug
diagrammerne til at pege på: "her er vi, her er Entra, her sender vi en mail gennem Resend."

Hvert flow har samme form: en linje om, hvad det gør, et diagram og de få ting, der er værd at
vide. Tingene hedder det, de hedder i koden, fx `accessToken`, `refreshToken` og `flowId`.
Kald til Entra og Graph står med deres rigtige navn i parentes. Beskederne, kunden ser, står i
oversigten og gentages kun, hvor de gør et diagram tydeligere. API'ets endpoints står samlet i
[bilaget](#bilag-hvor-i-koden) til sidst.

## Hvem er hvem

```mermaid
flowchart LR
    Kunde["Kundens browser"] --> Web
    subgraph Vores["Vores system i Azure"]
        Web["Web-appen<br/>apps/web"] --> API["FinoboPlatform.Api"]
        API --> PG[("Postgres<br/>privat netværk")]
        API -.-> KV["Key Vault"]
        API -.-> SB[("Service Bus<br/>kø")]
        Router["Entra mail router<br/>FinoboPlatform.EntraMailRouter"]
    end
    subgraph MS["Microsoft Entra External ID"]
        Native["Entra native auth"]
        Graph["Microsoft Graph"]
    end
    subgraph Andre["Tredjeparter"]
        Resend["Resend<br/>mail"]
        InMobile["inMobile<br/>SMS"]
        Raad["Raadtilbolig<br/>adresser og boligdata"]
        PostHog["PostHog<br/>analytics"]
        HubSpot["HubSpot<br/>kontakter"]
    end
    API --> Native
    API --> Graph
    API --> Resend
    Native --> Router
    Router --> Resend
    API --> InMobile
    API --> Raad
    API -.-> PostHog
    SB -.-> API
    API -.-> HubSpot
    Resend -.-> Indbakke
    InMobile -.-> Telefon["Kundens telefon"]
```

Browseren taler kun med web-appen. Web-appen taler kun med API'et. **Alle andre kald laver
API'et selv**: til databasen, Entra, mail, SMS og boligdata. Der er én undtagelse: Entra
kalder Entra mail router, når den har en kode, der skal på mail. Browseren kender hverken
databasen eller Entra og har ingen adgang til dem.

| Tjeneste | Ejer | Hvad vi bruger den til | Hvem kalder den |
| --- | --- | --- | --- |
| Web-appen | Os | Siderne, kunden ser. Holder kundens tokens i httpOnly cookies og kalder API'et på kundens vegne | Browseren |
| FinoboPlatform.Api | Os | Al forretningslogik, al autorisation og alle kald ud af huset | Kun web-appen |
| Postgres | Os, i Azure | Kundedata, lån, mål, beregninger, åbne `auth_flow`-rækker, `property_enrichment_cache`, en log over bookingforsøg (`meeting_booking`) og banklisten fra HubSpot (`bank`) | Kun API'et og migrator-jobbet ved udgivelse |
| Key Vault | Os, i Azure | Secrets, fx Graph-certifikatet og API-nøglerne til Resend og Raadtilbolig | API'et, web-appen og Entra mail router, når de starter |
| Entra native auth | Microsoft | Tjekker adgangskoder, udsteder tokens, kører sign-up og password reset. Laver koderne til sign-up og password reset, men sender dem ikke selv: de går til Entra mail router | API'et |
| Entra mail router | Os, i Azure | Tager imod koden fra Entra og sender den som mail gennem Resend. Egen container app, `FinoboPlatform.EntraMailRouter`. Ingen reserve: fejler den, sender Entra ingen kode | Kun Entra |
| Microsoft Graph | Microsoft | Administration af konti: `revokeSignInSessions` (log ud på alle enheder), sæt adgangskode, skift e-mail, skriv navn, slet konto | API'et |
| Resend | Tredjepart | Sender mail: koden, når en kunde skifter e-mail (fra API'et), og koderne til sign-up og password reset (fra Entra mail router) | API'et og Entra mail router |
| inMobile | Tredjepart | Sender OTP-koden på SMS i onboardingen | API'et |
| Raadtilbolig | Tredjepart | Adresseforslag og data om boligen | API'et |
| Service Bus | Os, i Azure | Kø til skrivninger til HubSpot. API'et lægger en besked i køen, og en processor i samme API tager den og skriver til HubSpot | API'et |
| HubSpot | Tredjepart | Modtager kontakter fra onboardingen, kun når kunden har givet samtykke til `marketing_information`. Skrivningen venter aldrig på HubSpot. Leverer også listen over banker, som API'et henter hver dag kl. 05 | API'et, gennem Service Bus. Banklisten henter API'et direkte |
| PostHog | Tredjepart | Analytics-events, fx `auth_logged_in` og `onboarding_account_created`. Kun hvor det er slået til | API'et og browseren |

Fejl, der kræver opmærksomhed, bliver meldt til Sentry. Den er udeladt af diagrammerne.

## Fire ting at kende før flowene

### Entra har to indgange

- **Entra native auth** er Entras native authentication API. API'et taler med den som den
  public client, kunden bruger (`finobo-web-customers`). Det er her, adgangskoder tjekkes,
  tokens udstedes, og sign-up og password reset foregår. Entra laver koderne i de to
  sidste, men sender dem ikke selv: den giver dem til Entra mail router, som sender dem på
  mail gennem Resend. Microsoft sender ingen mail som reserve.
- **Microsoft Graph** er Microsofts administrations-API. API'et kalder den app-only som
  `finobo-api-customers` med et certifikat fra Key Vault. Det er her, vi kalder
  `revokeSignInSessions`, sætter adgangskoder, skifter e-mail, skriver navne og sletter
  konti.

Browseren kalder aldrig nogen af dem. Native auth understøtter ikke CORS, så den kan slet
ikke kaldes fra en browser, og tokens skal ikke ligge, hvor sidens egen JavaScript kan nå dem.

### Tokens og cookies

Web-appen lægger alle tokens i httpOnly cookies, som sidens JavaScript ikke kan læse. API'et
sætter aldrig selv en cookie. Det sender tokens i response body, og web-appen sætter cookien.

| Cookie | Hvad den holder | Levetid |
| --- | --- | --- |
| `finobo_at` | `accessToken`, en JWT fra Entra | Cirka en time og et kvarter |
| `finobo_rt` | `refreshToken` fra Entra | Browseren gemmer den i 30 dage |
| `finobo_su` | `flowId` for en åben sign-up | 20 minutter |
| `finobo_pr` | `flowId` for et åbent password reset | 20 minutter |
| `finobo_ec` | `flowId` for et åbent skift af e-mail | 20 minutter |
| `finobo_otp_challenge` | `challengeToken`: den åbne OTP-challenge | 5 minutter |
| `finobo_phone_verified` | `phoneVerifiedToken`: beviset på, at kunden har nummeret | 1 time |

De to sidste er HMAC-signeret af API'et med en secret, som web-appen og API'et deler.

### Databasen bruges på to måder

- **Som kunden (RLS).** Når en kunde, der er logget ind, henter egne data, kører API'et
  forespørgslen som rollen `authenticated` med kundens konto-id. Postgres' row level security
  tjekker selv, at hver række tilhører kunden. Selv en fejl i koden kan ikke få den til at
  udlevere en anden kundes rækker.
- **Med backendens rettigheder (`service_role`).** Før der findes en konto, fx i onboardingen,
  ved sign-up og ved login, er der ingen kunde at køre som. Her beskytter koden og vores tests
  dataene.

API'et logger ind i databasen med sin egen managed identity. Der findes ingen
databaseadgangskode.

### To ting i databasen, der går igen

- **Revocation floor.** Kolonnen `sessions_valid_from` på `platform.person`. Alle
  `accessToken`s, der er udstedt før det tidspunkt, bliver afvist. Den sættes ved log ud på
  alle enheder (`POST /auth/signout/all`), ved skift af adgangskode og ved password reset.
  Almindelig log ud sætter den ikke.
- **`platform.auth_flow`.** En sign-up, et password reset og et skift af e-mail er åbne i op
  til 15 minutter og har fem forsøg på koden. Imens står de som en række i `auth_flow`. Et
  forsøg trækkes, før koden tjekkes, så mange gæt på én gang ikke kan snyde grænsen. Hvis
  fejlen ikke var en forkert kode, fx et nedbrud hos Entra, får kunden forsøget tilbage.

## Fælles mønstre

### Flow 1: Et kald fra browseren

Kort sagt: alt går gennem web-appens server, som lægger tokens på kaldet til API'et.

```mermaid
sequenceDiagram
    autonumber
    actor B as Kunden (browser)
    box rgba(46,125,50,0.12) Vores system i Azure
        participant W as Web-appen
        participant A as FinoboPlatform.Api
        participant D as Postgres
    end
    B->>W: Klik eller formular, cookies følger med
    opt accessToken udløber inden for et minut
        W->>A: Refresh (flow 3)
    end
    W->>A: Kald med Bearer accessToken, klient-IP og evt. proof-cookies
    A->>A: Rate limit pr. IP, validér token og autorisation
    A->>D: Læs eller skriv
    A-->>W: Svar
    W-->>B: Side eller besked
```

- Web-appen sender kundens IP i headeren `x-finobo-client-ip` sammen med
  `x-finobo-proxy-secret`, som kun web og API kender. Ellers ville alle kunder se ud til at
  komme fra web-appens egen IP, og rate limits ville ramme alle på én gang.
- `accessToken` kommer kun med på kald, der kræver, at kunden er logget ind.
  `phoneVerifiedToken` kommer med, hvis kunden har den.

### Flow 2: Route guard, er kunden logget ind?

Kort sagt: før dashboard og profil vises, kalder route guarden (`verifySession`) `GET
/auth/me` og spørger, hvem kunden er.

```mermaid
sequenceDiagram
    autonumber
    actor B as Kunden (browser)
    box rgba(46,125,50,0.12) Vores system i Azure
        participant W as Web-appen
        participant A as FinoboPlatform.Api
        participant D as Postgres
    end
    box rgba(0,120,212,0.12) Microsoft
        participant E as Entra native auth
    end
    B->>W: Åbn dashboard eller profil
    W->>A: GET /auth/me (Bearer accessToken)
    opt Første kald efter API'et er startet
        A->>E: Hent signing keys (OpenID metadata og JWKS), caches derefter
    end
    A->>A: Validér JWT: signatur, iss, aud, exp og scope
    A->>D: Læs platform.person: sessions_valid_from og e-mail
    alt Alt er i orden
        A-->>W: Kundens id og e-mail
        W-->>B: Siden vises
    else Intet token, ugyldigt token, eller udstedt før revocation floor
        A-->>W: 401
        W-->>B: Redirect til login
    end
```

- API'et spørger ikke Entra, om tokenet er gyldigt. Det validerer selv signaturen med Entras
  signing keys. Et `accessToken` udstedt før log ud på alle enheder ville derfor virke, til det
  udløber. Det er revocation floor i databasen, der afviser det.
- E-mailen kommer fra `platform.person`, ikke fra tokenet. Tokenet kan være udstedt før et
  skift af e-mail.
- Svarer API'et 502 (en tjeneste bagved er nede) eller 429 (rate limit), sendes kunden til
  login med en besked om det.

### Flow 3: Refresh

Kort sagt: web-appen bytter `refreshToken` til nye tokens, før `accessToken` udløber.

```mermaid
sequenceDiagram
    autonumber
    actor B as Kunden (browser)
    box rgba(46,125,50,0.12) Vores system i Azure
        participant W as Web-appen
        participant A as FinoboPlatform.Api
    end
    box rgba(0,120,212,0.12) Microsoft
        participant E as Entra native auth
    end
    B->>W: Hvilken som helst side
    W->>W: accessToken udløber om under et minut
    W->>A: POST /auth/refresh (refreshToken)
    A->>E: token (grant_type refresh_token)
    alt Entra siger ja
        E-->>A: Nyt accessToken og nyt refreshToken
        A-->>W: De nye tokens
        W-->>B: Nye cookies, og siden vises
    else Entra siger nej, eller Entra er nede
        E-->>A: Afvist eller intet svar
        A-->>W: 401 eller 502
        W-->>B: Cookies slettes, route guarden sender til login
    end
```

- Entra giver et nyt `refreshToken` ved hver refresh, og web-appen gemmer det nye. Ifølge
  Microsoft bliver det gamle ikke ugyldigt af at blive brugt. Det har vi ikke målt.
- Entra siger nej, hvis kontoen er logget ud på alle enheder, eller adgangskoden er skiftet
  eller nulstillet et andet sted.
- Refresh rører ikke databasen og har ingen rate limit.
- Kan web-appen slet ikke nå API'et, beholder den cookies og prøver igen ved næste side.
- Det hele sker i web-appens request middleware (`refreshSessionMiddleware`), før siden
  bliver renderet.

## Log ind og log ud

### Flow 4: Log ind, forkert adgangskode og ukendt e-mail

Kort sagt: API'et går tre skridt igennem hos Entra native auth og giver samme svar, uanset om
e-mailen eller adgangskoden er forkert.

```mermaid
sequenceDiagram
    autonumber
    actor B as Kunden (browser)
    box rgba(46,125,50,0.12) Vores system i Azure
        participant W as Web-appen
        participant A as FinoboPlatform.Api
        participant D as Postgres
    end
    box rgba(0,120,212,0.12) Microsoft
        participant E as Entra native auth
    end
    B->>W: E-mail og adgangskode
    W->>A: POST /auth/login
    A->>E: Start login (initiate)
    alt Ukendt e-mail
        E-->>A: user_not_found
        A-->>W: 401, forkert e-mail eller adgangskode
    else Kendt e-mail
        A->>E: Vælg metode (challenge), svar: password
        A->>E: Tjek adgangskoden (token, grant_type password)
        alt Forkert adgangskode
            E-->>A: Afvist
            A-->>W: 401, forkert e-mail eller adgangskode
        else Rigtig adgangskode
            E-->>A: accessToken og refreshToken
            A->>A: Læs oid og preferred_username fra tokenet
            A->>D: Sikr at platform.person findes, gør den normalt allerede
            A-->>W: Bruger og session
            W-->>B: Cookies sættes, videre til dashboard
        end
    end
```

- Ved en ukendt e-mail sender API'et aldrig adgangskoden til Entra.
- Entra svarer faktisk `user_not_found`. API'et skjuler det med vilje, så ingen kan teste,
  hvem der er kunde hos os.
- `oid` er kontoens id hos Entra. Det er det, `platform.person.auth_user_id` peger på.
- Efter login kører route guarden (flow 2), og kunden kommer til dashboardet. Et bekræftet
  telefonnummer er ikke et krav.
- Et vellykket login sender `auth_logged_in` til PostHog.

### Flow 5: Log ud

Kort sagt: almindelig log ud sletter kun tokens på denne enhed, så kundens andre enheder
forbliver logget ind. Log ud på alle enheder findes som `POST /auth/signout/all` i API'et,
men der er ingen knap til den i web-appen endnu.

**Del 1: Log ud på denne enhed**

```mermaid
sequenceDiagram
    autonumber
    actor B as Kunden (browser)
    box rgba(46,125,50,0.12) Vores system i Azure
        participant W as Web-appen
    end
    B->>W: Log ud
    W->>W: Slet finobo_at og finobo_rt (signOutDevice)
    W-->>B: Logget ud, videre til login
```

- **Der kaldes hverken API'et eller Entra.** Entra kan ikke afbryde én enheds session.
  `revokeSignInSessions` gælder altid hele kontoen, så en log ud på én enhed kan kun slette
  enhedens egne tokens. Sådan gør Microsofts eget native auth SDK også.
- **Tokens bliver slettet, ikke tilbagekaldt.** En kopi taget før log ud virker stadig:
  `accessToken` til det udløber, cirka en time og et kvarter. `refreshToken` kan fornyes igen
  og igen, fordi refresh ikke tjekker revocation floor, og hver refresh giver et nyt
  `refreshToken`, ifølge Microsoft med en ny levetid på 90 dage (ikke målt af os). Kopien
  virker, indtil kontoen logges ud på alle enheder, eller
  adgangskoden skiftes eller nulstilles. René har accepteret den afvejning (D178).
- **En kopi kræver adgang til enheden.** Cookies er httpOnly, så sidens JavaScript kan ikke
  læse dem.
- Browseren tømmer også sin egen cache og nulstiller PostHog.

**Del 2: Log ud på alle enheder (`POST /auth/signout/all`)**

```mermaid
sequenceDiagram
    autonumber
    actor B as Kunden (browser)
    box rgba(46,125,50,0.12) Vores system i Azure
        participant W as Web-appen, når knappen findes
        participant A as FinoboPlatform.Api
        participant D as Postgres
    end
    box rgba(0,120,212,0.12) Microsoft
        participant G as Microsoft Graph
    end
    B->>W: Log ud på alle enheder
    W->>A: POST /auth/signout/all (Bearer accessToken)
    A->>A: Validér token som i route guarden
    A->>G: revokeSignInSessions
    G-->>A: OK, alle refreshTokens er døde
    A->>D: Sæt sessions_valid_from til nu
    A-->>W: 204
    W-->>B: Cookies slettes
```

- **Ingen kalder den endnu.** Endpointet og `signOutAll` i den genererede klient er klar,
  så knappen kan bygges i web-appen, når der er brug for den.
- **Rækkefølgen er vigtig.** Revocation floor sættes efter Graph-kaldet, så der ikke kan
  udstedes et nyt token i mellemtiden, som ville slippe igennem.
- **Uden revocation floor** ville et allerede udstedt `accessToken` virke, til det udløber, op
  til en time og et kvarter. Graph kan kun stoppe `refreshToken`.
- **Fejler Graph**, svarer API'et med en fejl, og revocation floor bliver ikke sat. Så er intet
  afbrudt, og kunden kan prøve igen. Fejlen meldes til Sentry.

## Oprettelse

### Flow 6: Sign-up fra login-siden

Kort sagt: vi gemmer navn og e-mail, Entra laver en kode, som Entra mail router sender, og
når koden passer, opretter Entra kontoen, og vi kobler den til `platform.person`.

**Del 1: Kunden udfylder formularen**

```mermaid
sequenceDiagram
    autonumber
    actor B as Kunden (browser)
    box rgba(46,125,50,0.12) Vores system i Azure
        participant W as Web-appen
        participant A as FinoboPlatform.Api
        participant D as Postgres
        participant M as Entra mail router
    end
    box rgba(0,120,212,0.12) Microsoft
        participant E as Entra native auth
    end
    participant I as Kundens indbakke
    B->>W: Fornavn, efternavn og e-mail
    W->>A: POST /auth/signup
    A->>D: Opret platform.person uden login
    A->>E: Start sign-up (signup/start)
    alt Adressen har allerede en konto
        E-->>A: user_already_exists
        A-->>W: 409, der findes allerede en konto
    else Adressen er ledig
        A->>E: Send kode (signup/challenge)
        E->>M: Adressen og koden (otp-send)
        M-)I: 8-cifret kode, sendt gennem Resend
        A->>D: Gem auth_flow-række med Entras continuation token
        A-->>W: 202 med flowId
        W-->>B: flowId i httpOnly cookie, kodefeltet vises
    end
```

**Del 2: Kunden skriver koden**

```mermaid
sequenceDiagram
    autonumber
    actor B as Kunden (browser)
    box rgba(46,125,50,0.12) Vores system i Azure
        participant W as Web-appen
        participant A as FinoboPlatform.Api
        participant D as Postgres
    end
    box rgba(0,120,212,0.12) Microsoft
        participant E as Entra native auth
        participant G as Microsoft Graph
    end
    B->>W: Koden
    W->>A: POST /auth/signup/confirm (flowId fra cookien og koden)
    A->>D: Træk ét forsøg, hvis flowet er åbent og har forsøg tilbage
    A->>E: Indløs koden (signup/continue)
    alt Forkert kode
        E-->>A: Afvist
        A-->>W: 400, koden er forkert eller udløbet
    else Rigtig kode
        E-->>A: credential_required
        A->>A: Lav en tilfældig adgangskode (HiddenPassword)
        A->>E: Sæt adgangskoden (signup/continue)
        A->>E: Hent tokens (token, grant_type continuation_token)
        E-->>A: Kontoen findes nu, accessToken og refreshToken
        A->>D: Sæt auth_user_id på platform.person og luk flowet
        A->>G: Skriv givenName, surname og displayName (PATCH user)
        A-->>W: 201, bruger og session
        W-->>B: Cookies sættes, finobo_su slettes
    end
```

- **`platform.person` oprettes først** og bliver liggende, uanset hvad Entra svarer. Navn og
  e-mail er et lead, også uden en konto.
- **Koden er Entras, men mailen er vores.** Entra laver koden og giver den til Entra mail
  router, som sender den gennem Resend. Vi gemmer kun Entras continuation token i `auth_flow`.
  Der er én mailskabelon på dansk til sign-up og password reset, for Entra siger ikke, hvilket
  af de to det er. Hver adresse kan få højst fem koder i løbet af 15 minutter.
- **Adgangskoden er skjult.** Entra kræver en adgangskode for at oprette kontoen
  (`credential_required`), så API'et laver en tilfældig, som ingen kender (`HiddenPassword`).
  Kunden vælger sin egen senere via password reset (flow 13) eller profilen (flow 12).
- **Navnet skrives via Graph til sidst.** Med vores user flow smider Entra navnet væk ved
  sign-up, så vi skriver det bagefter. Fejler det, virker kontoen stadig, og fejlen meldes til
  Sentry.
- **Ny kode:** web-appen kalder `POST /auth/verify-email` med `flowId`. API'et finder flowet
  og kalder `signup/challenge` igen. En ny kode giver ikke flere forsøg eller mere tid.
- **Intet telefonnummer:** en kunde fra sign-up har ikke bekræftet et telefonnummer og kommer
  alligevel ind på dashboardet og profilen. Kun onboardingen kræver et verificeret nummer, via
  `phoneVerifiedToken`.

## Onboarding

Onboardingen er en række skridt i browseren. Her er, hvilke tjenester hvert skridt rører:

```mermaid
flowchart TD
    S1["Adresse<br/>API og Raadtilbolig"] --> S2["Bekræft bolig<br/>API, property_enrichment_cache og Raadtilbolig"]
    S2 --> S3["Lån<br/>kun i browseren"]
    S3 --> S4["Kontaktoplysninger, lead<br/>API og Service Bus"]
    S4 --> S5["Telefonnummer, OTP sendes<br/>API og inMobile"]
    S5 --> S6["OTP-kode, derefter beregning<br/>API, Raadtilbolig og Service Bus"]
    S6 --> S7["Økonomitjek<br/>API, PostHog og Service Bus"]
    S7 -- "ja" --> S8["Mål<br/>kun i browseren"]
    S7 -- "nej" --> S9
    S8 --> S9["Resultat<br/>vises fra browseren"]
    S9 --> S10["Bekræft e-mail, create-account<br/>API, Postgres og Entra"]
    S10 --> S11["Mailkode, confirm-account<br/>API, Entra, Postgres og Graph"]
```

Indtil "Bekræft e-mail" gemmer vi intet om kunden i databasen. HubSpot får dog en kontakt
undervejs, hvis kunden har givet samtykke til `marketing_information` (se
[HubSpot-skrivninger](#hubspot-skrivninger-i-onboardingen)). Det eneste, der skrives før,
er boligdata i `property_enrichment_cache`. Alt det andet, kunden udfylder, ligger i
browseren, til det hele sendes samlet i flow 10.

### Flow 7: Adresse og bolig

Kort sagt: API'et henter adresseforslag og boligdata hos Raadtilbolig og cacher boligdata i
30 dage.

```mermaid
sequenceDiagram
    autonumber
    actor B as Kunden (browser)
    box rgba(46,125,50,0.12) Vores system i Azure
        participant W as Web-appen
        participant A as FinoboPlatform.Api
        participant D as Postgres
    end
    box rgba(230,120,0,0.12) Tredjeparter
        participant C as AWS Cognito
        participant T as Raadtilbolig
    end
    B->>W: Skriver adressen
    W->>A: GET /address/search
    opt API'et har intet gyldigt Cognito-token
        A->>C: Hent access token (client credentials), genbruges til det udløber
    end
    A->>T: Adresseforslag (autocomplete)
    T-->>A: Forslag
    A-->>W: Forslag
    W-->>B: Liste med adresser
    B->>W: Vælger en adresse
    W->>A: POST /address/enrich
    A->>D: Ligger boligen i property_enrichment_cache?
    alt Ja, og højst 30 dage gammel
        D-->>A: Boligdata
    else Nej
        A->>T: Hent boligdata (bolig)
        alt Raadtilbolig kender boligen
            T-->>A: Type, areal, BBR, værdier og tinglyste lån
            A->>A: Vælg værdi: modelestimat, fri handel, offentlig vurdering
            opt Svaret er helt, Tinglysning svarede også
                A->>D: Upsert i property_enrichment_cache
            end
        else Raadtilbolig fejler eller kender ikke boligen
            T-->>A: Fejl, intet svar, 404 eller et svar uden bolig
            A->>A: Brug den valgte adresse alene, uden boligdata og lån, og gem den ikke
        end
    end
    A-->>W: Boligen, med estimeret værdi hvis Raadtilbolig svarede
    W-->>B: Bekræft bolig
```

- Raadtilbolig kræver et access token fra AWS Cognito. API'et henter det én gang og genbruger
  det, ellers ville hvert tastetryk koste et ekstra kald.
- Søgningen kører, mens kunden skriver (debounced). Derfor er rate limit 60 søgninger i
  minuttet pr. IP. Enrich har 15 i minuttet.
- Svarer Raadtilbolig ikke på boligopslaget, eller kender den ikke boligen, svarer API'et med den
  adresse, kunden valgte, uden boligdata og lån. Det svar gemmes ikke i `property_enrichment_cache`.
- Er Tinglysning nede, svarer Raadtilbolig med boligdata uden lån. API'et sender boligen uden lån og
  gemmer den ikke, så lånene kommer med igen, når Tinglysning er oppe.
- Svarer Raadtilbolig ikke på søgningen, går onboardingen i stå allerede her.
- Den berigede bolig skal sendes uændret med tilbage i flow 9 som `property`.

### Flow 8: Telefon-bekræftelse med OTP på SMS

Kort sagt: API'et sender en OTP-kode gennem inMobile og giver et HMAC-signeret
`phoneVerifiedToken`, når koden passer. Intet gemmes i databasen. Kontaktskridtet før OTP
sender et lead til `POST /onboarding/lead`, og `POST /otp/verify` kan sende et `lead` med.

```mermaid
sequenceDiagram
    autonumber
    actor B as Kunden (browser)
    box rgba(46,125,50,0.12) Vores system i Azure
        participant W as Web-appen
        participant A as FinoboPlatform.Api
    end
    box rgba(230,120,0,0.12) Tredjeparter
        participant S as inMobile
        participant Q as Service Bus
    end
    participant P as Kundens telefon
    B->>W: Navn og e-mail
    W->>A: POST /onboarding/lead
    opt Samtykke til marketing_information
        A-)Q: Skriv kontakten til HubSpot
    end
    A-->>W: 204
    B->>W: Telefonnummer
    W->>A: POST /otp/send
    A->>A: Højst 3 koder pr. nummer på 5 minutter og 4 på et døgn
    A->>A: Lav en 4-cifret kode og HMAC-signér challengeToken
    A->>S: Send SMS
    S-)P: 4-cifret kode
    A-->>W: challengeToken
    W-->>B: challengeToken i finobo_otp_challenge, kodefeltet vises
    B->>W: Koden
    W->>A: POST /otp/verify, finobo_otp_challenge sendes med
    A->>A: Tjek signatur, udløb og højst 5 forkerte pr. nummer på 5 minutter og 10 på et døgn
    alt Forkert kode
        A-->>W: 400 med challengeToken igen
        W-->>B: Prøv igen
    else Rigtig kode
        opt lead med samtykke til marketing_information
            A-)Q: Skriv telefonnummeret til HubSpot
        end
        A-->>W: phoneVerifiedToken, gælder en time
        W-->>B: phoneVerifiedToken i finobo_phone_verified
    end
```

- **`challengeToken`** indeholder nummeret, udløbstiden og en HMAC-SHA256 af koden, bundet til
  nummer og udløbstid med API'ets hemmelighed. Hele tokenet er HMAC-signeret af API'et. Selve koden
  står ikke i den. Derfor behøver API'et ikke gemme noget.
- **Grænserne tælles i API'ets hukommelse** (`InMemoryOtpAttemptStore`), ikke i databasen.
  Derfor kører API'et på én replica i alle miljøer. Med flere ville hver få sine egne tællere.
- **Web og API skal have samme `OnboardingProof`-secret.** Er den forskellig, lykkes
  OTP-koden, men `phoneVerifiedToken` bliver afvist i næste skridt, og kunden sendes tilbage
  til onboardingen.
- **På dev** skrives OTP-koden i loggen i stedet for at blive sendt, hvis API-nøglen til
  inMobile mangler.
- `POST /onboarding/lead` sender `onboarding_lead_submitted_initial` til PostHog, når brugeren har
  givet samtykke til statistik. Det sker ved navn og e-mail, samme skridt som HubSpot får leadet,
  ikke ved SMS-koden. Webben sender kun leadet, når der er samtykke til marketing.
- `POST /onboarding/lead` har ingen credential. Svaret er 204, uanset om leadet kom i køen.

### Flow 9: Beregning og økonomitjek

Kort sagt: API'et regner resultatet ud uden at gemme noget, og økonomitjekket er et
PostHog-event. Begge kald lægger en skrivning til HubSpot i køen, når `consents` giver
samtykke til `marketing_information`, og økonomitjekket kun, når `result` også er med.

```mermaid
sequenceDiagram
    autonumber
    actor B as Kunden (browser)
    box rgba(46,125,50,0.12) Vores system i Azure
        participant W as Web-appen
        participant A as FinoboPlatform.Api
    end
    box rgba(230,120,0,0.12) Tredjeparter
        participant T as Raadtilbolig
        participant H as PostHog
        participant Q as Service Bus
    end
    Note over B,A: Lige efter en rigtig OTP-kode
    W->>A: POST /onboarding/calculate (boligværdi, lån, email, consents, property, household, phoneVerifiedToken)
    A->>A: Tjek phoneVerifiedToken
    opt UseRaadtilboligRates er slået til
        A->>T: POST /v3/rates, ét kald
        T-->>A: Dagens renter
    end
    A->>A: Regn resultatet ud
    opt Samtykke til marketing_information
        A-)Q: Skriv bolig og beregning til HubSpot
    end
    A->>A: Gem sagen og beregningen på en person uden login og kontaktoplysninger
    A-->>W: Resultatet og caseId
    W-->>B: Økonomitjek
    B->>W: Accepterer økonomitjekket
    W->>A: POST /onboarding/economic-check (email, consents, result, phoneVerifiedToken)
    A-)H: onboarding_lead_submitted_full og calculator_economic_check_accepted eller _declined
    opt Samtykke til marketing_information, og result er med
        A-)Q: Skriv svaret til HubSpot
    end
    A-->>W: 204
    W-->>B: Mål, og derefter resultatet
```

- Beregneren er vores egen (`FinoboPlatform.Calculator`). Svarer Raadtilbolig ikke, regner
  den med de konfigurerede renter og logger en advarsel.
- "AI"-teksterne på resultatsiden er faste tekster. Der kaldes ingen AI-tjeneste.
- Skærmen med "AI" der arbejder er kun en animation i browseren.
- Både ja og nej til økonomitjekket kalder `POST /onboarding/economic-check`, og resultatet
  vises uden at vente på kaldet.
- Uden gyldigt `phoneVerifiedToken` svarer API'et 403 på begge kald.
- `POST /onboarding/calculate` gemmer ejendommen, målene, lånene, en husstand med det antal voksne
  og børn, der blev sendt, og beregningen på en person uden login, e-mail, telefon og navn og
  svarer med `caseId`, personens id. Sagen kan claimes,
  indtil telefonbeviset udløber. Fejler en af skrivningerne, svarer API'et 500, men
  HubSpot-skrivningen er allerede lagt i køen.
- `POST /onboarding/calculate` kræver `email`, `consents`, `property` og `household`
  (`adults` 1-2 og `children` 0-10). Med samtykke til `marketing_information` kommer
  antallet af voksne og børn med i HubSpot-skrivningen.
  `property` er den berigede bolig fra `POST /address/enrich`, sendt tilbage uændret.
  Beregningen og HubSpot tager postnummeret fra `property.zipCode`, så ruten har intet
  `zipCode` på øverste niveau.
  `POST /onboarding/economic-check` kræver `email` og `consents`. `email` skal være den
  adresse, kontaktskridtet indsamlede, for `phoneVerifiedToken` bærer kun telefonnummeret.
- Beregningen og `POST /onboarding/create-account` tager højst 3 `realkredit`-lån og 2 af hver anden
  slags: `banklaan`, `car`, `consumer`, `student` og `family`. Lånets `note` er højst 2000
  tegn og `otherVariableRateType` højst 120. Over grænsen svarer API'et 400.

#### HubSpot-skrivninger i onboardingen

`POST /onboarding/lead`, `POST /otp/verify` med `lead`, `POST /onboarding/economic-check` og
`POST /onboarding/calculate` lægger hver en skrivning i en Service Bus-kø, men kun
når `consents` giver samtykke til `marketing_information`. `POST /onboarding/economic-check`
kræver desuden, at `result` er med. Ellers droppes skrivningen. En
processor i API'et tager beskeden og opretter eller opdaterer kontakten i HubSpot ud fra
e-mailen.

- **Svaret venter aldrig på HubSpot.** Kan skrivningen ikke komme i køen inden for 5 sekunder,
  meldes det til Sentry, og kundens flow fortsætter. Skrivningen er så tabt.
- Svaret er det samme med og uden samtykke.
- Mangler Service Bus eller adgangen til HubSpot, droppes skrivningen. Det gælder lokalt, i
  tests og i prod, indtil prod har en portal.
- Detaljerne står i [`shared/hubspot-upload.md`](api/shared/hubspot-upload.md).

### Flow 10: Onboarding gennemført, kontoen oprettes

Kort sagt: vi gemmer alt fra onboardingen, Entra laver en kode, som Entra mail router sender,
og når koden passer, opretter Entra kontoen. Går noget galt, efter kontoen findes, sletter vi den igen.

**Del 1: Kunden trykker "Bekræft e-mail"**

```mermaid
sequenceDiagram
    autonumber
    actor B as Kunden (browser)
    box rgba(46,125,50,0.12) Vores system i Azure
        participant W as Web-appen
        participant A as FinoboPlatform.Api
        participant D as Postgres
        participant M as Entra mail router
    end
    box rgba(0,120,212,0.12) Microsoft
        participant E as Entra native auth
    end
    participant I as Kundens indbakke
    B->>W: Bekræft e-mail
    W->>A: POST /onboarding/create-account (alt fra onboardingen, phoneVerifiedToken)
    A->>A: Tjek phoneVerifiedToken, og at nummeret er det i kontaktoplysningerne
    A->>D: Opret platform.person uden login
    A->>D: start_onboarding_session: bolig og værdi
    A->>D: save_onboarding_goals: mål
    A->>D: save_onboarding_loans: lån
    A->>D: save_contact_with_consents: kontakt og samtykker
    A->>A: Regn resultatet ud
    A->>D: create_calculator_run: gem beregningen
    A->>E: Start sign-up (signup/start)
    alt Adressen har allerede en konto
        E-->>A: user_already_exists
        A-->>W: 409, der findes allerede en konto
    else Adressen er ledig
        A->>E: Send kode (signup/challenge)
        E->>M: Adressen og koden (otp-send)
        M-)I: 8-cifret kode, sendt gennem Resend
        A->>D: Gem auth_flow-række (onboarding_sign_up)
        A-->>W: 202 med flowId
        W-->>B: flowId i finobo_su, kodefeltet vises
    end
```

**Del 2: Kunden skriver koden**

```mermaid
sequenceDiagram
    autonumber
    actor B as Kunden (browser)
    box rgba(46,125,50,0.12) Vores system i Azure
        participant W as Web-appen
        participant A as FinoboPlatform.Api
        participant D as Postgres
    end
    box rgba(0,120,212,0.12) Microsoft
        participant E as Entra native auth
        participant G as Microsoft Graph
    end
    B->>W: Koden
    W->>A: POST /onboarding/confirm-account (flowId, kode, phoneVerifiedToken)
    A->>D: Træk ét forsøg
    A->>E: signup/continue med koden, HiddenPassword, derefter token
    E-->>A: Kontoen findes nu, accessToken og refreshToken
    A->>D: Sæt auth_user_id på platform.person
    A->>D: Sæt phone_confirmed_at og onboarding_completed_at
    alt Koblingen eller markeringen fejler
        A->>D: Fjern auth_user_id igen
        A->>G: Slet kontoen (DELETE user)
        A-->>W: Fejl, kunden kan prøve igen
    else Alt lykkes
        A->>G: Skriv givenName, surname og displayName (PATCH user)
        A-->>W: 201, bruger og session
        W-->>B: Cookies sættes, kontoen er oprettet
    end
```

- **Del 1 fortryder intet.** Fejler noget i del 1, bliver det, der allerede er gemt,
  liggende. Onboardingen er stadig åben, så kunden kan prøve igen.
- **Del 2 fortryder kontoen.** Fejler koblingen eller markeringen, sletter vi kontoen hos
  Entra med det samme. Kundens oplysninger, lån og mål bliver liggende. Der må aldrig stå en
  halv konto tilbage, som kunden kan logge ind på, men ikke bruge.
- **Oprydningen kan ikke annulleres.** Den kører med `CancellationToken.None`, selvom kunden
  lukker siden, for det er ofte netop det, der fik oprettelsen til at fejle.
- **Beregningen gemmes i del 1**, så den kan vises igen senere. API'et har `GET
  /onboarding/result`, der henter den, men web-appen bruger det ikke endnu.
- **`onboarding_completed_at` lukker onboardingen.** Når den er sat, afviser databasen flere
  skrivninger fra onboardingen.
- **Koden, forsøgene og `HiddenPassword`** virker som i flow 6. Navnet skrives til allersidst,
  fordi en fejlet markering ellers ville skrive navn på en konto, der bliver slettet et
  øjeblik efter.

## Ændringer på kontoen

### Flow 11: Skift e-mail

Kort sagt: vi sender selv to koder gennem Resend, først til den nuværende adresse og så til
den nye. Først når begge passer, skifter vi adressen hos Entra via Graph og i
`platform.person`.

**Del 1: Kunden skriver en ny e-mail**

```mermaid
sequenceDiagram
    autonumber
    actor B as Kunden (browser)
    box rgba(46,125,50,0.12) Vores system i Azure
        participant W as Web-appen
        participant A as FinoboPlatform.Api
        participant D as Postgres
    end
    box rgba(230,120,0,0.12) Tredjeparter
        participant R as Resend
    end
    participant I as Den nuværende indbakke
    B->>W: Ny e-mail
    W->>A: Route guard (flow 2)
    W->>A: PATCH /auth/email (Bearer accessToken)
    A->>D: Læs kundens nuværende e-mail
    alt Samme adresse som før
        A-->>W: 400, det er allerede din e-mailadresse
    else Ny adresse
        A->>A: Lav en 6-cifret kode
        A->>D: Erstat et evt. åbent flow, kun SHA-256-hash af koden gemmes
        A->>R: Send koden til den nuværende adresse
        R-)I: 6-cifret kode
        A-->>W: 202 med flowId
        W-->>B: flowId i finobo_ec, kodefeltet vises
    end
```

**Del 2: Kunden skriver koden fra den nuværende adresse**

```mermaid
sequenceDiagram
    autonumber
    actor B as Kunden (browser)
    box rgba(46,125,50,0.12) Vores system i Azure
        participant W as Web-appen
        participant A as FinoboPlatform.Api
        participant D as Postgres
    end
    box rgba(230,120,0,0.12) Tredjeparter
        participant R as Resend
    end
    participant I as Den nye indbakke
    B->>W: Koden
    W->>A: POST /auth/email/confirm-current (flowId fra cookien og koden)
    A->>D: Træk ét forsøg på kundens eget flow
    A->>A: Sammenlign hash af koden
    alt Forkert kode
        A-->>W: 400, koden er forkert eller udløbet
    else Rigtig kode
        A->>D: Flyt flowet til næste trin med ny kode-hash og ny udløbstid
        A->>R: Send en ny kode til den nye adresse
        R-)I: 6-cifret kode
        A-->>W: 202
        W-->>B: finobo_ec sættes igen, kodefeltet vises igen
    end
```

**Del 3: Kunden skriver koden fra den nye adresse**

```mermaid
sequenceDiagram
    autonumber
    actor B as Kunden (browser)
    box rgba(46,125,50,0.12) Vores system i Azure
        participant W as Web-appen
        participant A as FinoboPlatform.Api
        participant D as Postgres
    end
    box rgba(0,120,212,0.12) Microsoft
        participant G as Microsoft Graph
    end
    B->>W: Koden fra den nye adresse
    W->>A: POST /auth/email/confirm (flowId fra cookien og koden)
    A->>D: Træk ét forsøg på kundens eget flow
    A->>A: Sammenlign hash af koden
    alt Forkert kode
        A-->>W: 400, koden er forkert eller udløbet
    else Rigtig kode
        A->>G: Skift login-adressen (PATCH user identities)
        alt Graph afviser
            G-->>A: Afvist
            A-->>W: 409, e-mailadressen er allerede i brug
        else Graph siger ja
            A->>D: Opdatér e-mail på platform.person og slet flowet
            A-->>W: 204
            W-->>B: Din e-mailadresse er opdateret
        end
    end
```

- **Det er de eneste koder, API'et selv mailer.** Entra har ingen måde at verificere en ny
  adresse på uden for sign-up, så verifikationen er vores egen. Koderne til sign-up og
  password reset sender Entra mail router.
- **Den nuværende adresse bevises først,** så en kapret session alene ikke kan flytte kontoen
  til en anden adresse.
- **Koderne gemmes ikke**, kun en SHA-256-hash af dem. Hver gælder i 15 minutter med fem
  forsøg pr. trin, og en kode fra det første trin kan ikke bruges i det andet.
- **Om adressen er optaget,** finder vi først ud af hos Graph i del 3. Da har kunden allerede
  vist, at de kan læse mailen, så svaret afslører ikke noget.
- **Sessionen fortsætter.** Ingen enheder logges ud.
- **Den gamle adresse virker i nogle minutter endnu**, mens Entra konvergerer. Det kan vi
  ikke lukke.
- **Svarer Resend ikke**, bliver koden ikke sendt (502), og flowet udløber af sig selv.

### Flow 12: Skift adgangskode

Kort sagt: vi logger alle enheder ud, sætter den nye adgangskode via Graph og logger kunden
ind igen med den.

```mermaid
sequenceDiagram
    autonumber
    actor B as Kunden (browser)
    box rgba(46,125,50,0.12) Vores system i Azure
        participant W as Web-appen
        participant A as FinoboPlatform.Api
        participant D as Postgres
    end
    box rgba(0,120,212,0.12) Microsoft
        participant E as Entra native auth
        participant G as Microsoft Graph
    end
    B->>W: Ny adgangskode to gange
    W->>A: Route guard (flow 2)
    W->>A: PATCH /auth/password (Bearer accessToken)
    A->>A: Tjek reglerne: 8 tegn og 3 af 4 slags tegn
    A->>D: Læs kundens e-mail
    A->>G: revokeSignInSessions
    A->>G: Sæt ny adgangskode (PATCH user passwordProfile)
    A->>D: Sæt sessions_valid_from til nu
    A->>E: Log ind med den nye adgangskode (initiate, challenge, token)
    E-->>A: Nyt accessToken og refreshToken
    A-->>W: 200, bruger og session
    W-->>B: Nye cookies, adgangskoden er opdateret
```

- **`revokeSignInSessions` kommer før adgangskoden sættes.** Vi har målt det: sættes
  adgangskoden først, afviser Entra den nye adgangskode med `AADSTS50126` i op til fem
  minutter, og kunden kan ikke logges ind igen.
- **At sætte en adgangskode via Graph logger ingen ud.** Derfor er `revokeSignInSessions` et
  selvstændigt kald.
- **Revocation floor sættes før det nye login**, ellers ville det afvise det nye token.
- **Kunden skal ikke skrive sin nuværende adgangskode.** Kunden er allerede logget ind.
- **Går noget galt, efter sessionerne er afbrudt,** svarer API'et 401 med
  `details.passwordChanged`, så beskeden kan sige, hvilken adgangskode der virker nu, og
  web-appen sletter cookies.

### Flow 13: Password reset

Kort sagt: Entra laver en kode, som Entra mail router sender, og når koden passer, logger vi
alle enheder ud, sætter den nye adgangskode gennem Entras reset-flow og logger kunden ind.

**Del 1: Kunden skriver sin e-mail**

```mermaid
sequenceDiagram
    autonumber
    actor B as Kunden (browser)
    box rgba(46,125,50,0.12) Vores system i Azure
        participant W as Web-appen
        participant A as FinoboPlatform.Api
        participant D as Postgres
        participant M as Entra mail router
    end
    box rgba(0,120,212,0.12) Microsoft
        participant E as Entra native auth
    end
    participant I as Kundens indbakke
    B->>W: E-mail
    W->>A: POST /auth/forgot-password
    A->>D: Findes en platform.person med konto på adressen?
    alt Nej
        A->>A: Lav et flowId, der ikke peger på noget
    else Ja
        A->>E: Start reset (resetpassword/start)
        A->>E: Send kode (resetpassword/challenge)
        E->>M: Adressen og koden (otp-send)
        M-)I: 8-cifret kode, sendt gennem Resend
        A->>D: Gem auth_flow-række med Entras continuation token
    end
    A-->>W: 202 med flowId, samme svar i begge tilfælde
    W-->>B: flowId i finobo_pr, felter til kode og ny adgangskode
```

**Del 2: Kunden skriver koden og en ny adgangskode**

```mermaid
sequenceDiagram
    autonumber
    actor B as Kunden (browser)
    box rgba(46,125,50,0.12) Vores system i Azure
        participant W as Web-appen
        participant A as FinoboPlatform.Api
        participant D as Postgres
    end
    box rgba(0,120,212,0.12) Microsoft
        participant E as Entra native auth
        participant G as Microsoft Graph
    end
    B->>W: Koden og ny adgangskode
    W->>A: POST /auth/forgot-password/confirm (flowId, kode, ny adgangskode)
    A->>A: Tjek adgangskodens regler
    A->>D: Træk ét forsøg
    A->>D: Hører adressen stadig til samme platform.person?
    A->>E: Indløs koden (resetpassword/continue)
    alt Forkert kode
        E-->>A: Afvist
        A-->>W: 400, koden virkede ikke
    else Rigtig kode
        A->>D: Luk flowet, det kan ikke bruges igen
        A->>G: revokeSignInSessions
        A->>E: Sæt den nye adgangskode (resetpassword/submit)
        A->>E: Poll til succeeded (resetpassword/poll_completion), højst 15 sekunder
        A->>D: Sæt sessions_valid_from til nu
        A->>E: Log ind med den nye adgangskode (initiate, challenge, token)
        E-->>A: accessToken og refreshToken
        A-->>W: 200, bruger og session
        W-->>B: Cookies sættes, kunden er logget ind
    end
```

- **Ukendte adresser når aldrig Entra.** Kunden får samme 202 og et `flowId`, men der sendes
  ingen kode, og enhver kode bliver afvist. Ingen skal kunne teste, hvem der er kunde.
- **Adgangskoden sættes gennem Entras eget reset-flow**, ikke gennem Graph som i flow 12.
  Sessionerne afbrydes stadig med `revokeSignInSessions`.
- **Flowet lukkes, så snart koden er godtaget.** Fejler noget derefter, skal kunden starte et
  nyt reset med en ny kode.
- **Rækkefølgen er den samme som i flow 12** og af samme grunde: `revokeSignInSessions`, ny
  adgangskode, revocation floor, login.
- **Her vælger nye kunder** fra flow 6 og flow 10 deres første adgangskode.

## Kundens egne data

### Flow 14: Dashboard og profil

Kort sagt: API'et kører forespørgslerne som kunden, og RLS udleverer kun kundens egne rækker.

```mermaid
sequenceDiagram
    autonumber
    actor B as Kunden (browser)
    box rgba(46,125,50,0.12) Vores system i Azure
        participant W as Web-appen
        participant A as FinoboPlatform.Api
        participant D as Postgres (RLS som kunden)
    end
    B->>W: Åbn dashboard
    W->>A: Route guard (flow 2)
    W->>A: GET /dashboard (Bearer accessToken)
    A->>A: Samme validering som route guarden
    A->>D: Åbn scope som rollen authenticated med kundens oid
    A->>D: Læs person, goal og property_value
    A->>D: Læs loan og mortgage_loan
    D-->>A: Kun kundens egne rækker
    A->>A: Regn tallene ud: gæld, gennemsnitsrente, boligværdi og LTV
    A-->>W: Tallene, uformaterede
    W-->>B: Tallene på dansk eller engelsk
```

- **Databasen filtrerer selv.** Selv hvis koden bad om en anden kundes rækker, ville RLS
  ikke udlevere dem.
- **Tallene formateres i web-appen**, fordi det er den, der kender kundens sprog.
- **Profilen følger samme mønster** (`GET` og `PATCH /person`). Kunden kan selv rette navn og
  adresse. E-mail og telefon kan ikke rettes her, og databasens column grants ville afvise
  det. E-mail skiftes i flow 11.
- **Samtykker** gemmes med `append_consent_event` som et nyt event hver gang, så historikken
  bevares.

## Når en tjeneste er nede

| Nede | Flow, der rammes | Hvad kunden ser | Hvad vi får at vide |
| --- | --- | --- | --- |
| Entra native auth | 4, 6, 10, 12 og 13 | "Tjenesten er midlertidigt utilgængelig. Prøv igen om lidt." (502) | Fejlen meldes til Sentry |
| Entra native auth | 3, refresh | Kunden bliver logget ud og skal logge ind igen | Fejlen meldes til Sentry |
| Microsoft Graph | 5 del 2, log ud på alle enheder | En fejl. Intet er afbrudt, og revocation floor er ikke sat | Fejlen meldes til Sentry |
| Microsoft Graph | 11 og 12 | En fejl. I flow 12 er intet ændret, hvis `revokeSignInSessions` fejler | Fejlen meldes til Sentry |
| Microsoft Graph | Navnet i flow 6 og 10 | Intet. Kontoen virker uden navn | Fejlen meldes til Sentry |
| Resend | 11 | "Tjenesten er midlertidigt utilgængelig." Flowet udløber af sig selv | Fejlen logges |
| Entra mail router eller Resend | 6, 10 og 13 | Ingen kode kommer, for Microsoft sender ikke en reserve. Hvad API'ets kald til Entra får tilbage, og hvad kunden ser, er ikke målt endnu | Kun en mail, Resend ikke tog imod, meldes til Sentry, med mærket `service: entra-mail-router`. For mange koder til én adresse giver en advarsel i loggen, og er routeren nede, melder den ikke selv noget |
| inMobile | 8 | "Kunne ikke sende SMS-kode. Prøv igen." | Fejlen logges |
| Raadtilbolig | 7 | Fejler søgningen, går onboardingen i stå ved første skridt (502). Fejler boligopslaget, fortsætter den med adressen alene | Vores egne fejl (4xx, ændret svarform, manglende konfiguration) meldes til Sentry. Timeout, ingen forbindelse og 5xx logges kun, og en fejlet søgning tæller med i `API: 5xx share high` |
| Postgres | Næsten alle. Refresh, OTP, beregning og log ud på denne enhed virker uden | En fejl | Fejlen meldes til Sentry |
| Service Bus eller HubSpot | 8 og 9, kun skrivningen til HubSpot | Intet. Svaret venter ikke på HubSpot | Fejlen meldes til Sentry, og skrivningen er tabt eller opgivet |
| PostHog | Ingen | Intet | Eventet går tabt |

En fejl hos Entra bliver aldrig vist som "forkert adgangskode". Et nedbrud må ikke gemme sig
bag en besked, der lyder som kundens egen fejl.

## Sådan kommer en ny version ud

```mermaid
flowchart LR
    Merge["En merge til staging"] --> Build["GitHub Actions bygger images<br/>API, migrator og web"]
    Build --> ACR["Azure Container Registry"]
    ACR --> Job["Migrator-jobbet<br/>Container Apps job"]
    Job --> PG[("Postgres")]
    Job -- "kun hvis det lykkedes" --> API["Ny revision af<br/>FinoboPlatform.Api"]
    API -- "efter API'et" --> Web["Ny revision af<br/>web-appen"]
```

- **Databasen migreres først**, og API'et deployes kun, hvis det lykkedes.
- **Starter en ny revision ikke korrekt**, kører den gamle videre.
- **Migrator-jobbet og API'et logger ind med hver sin managed identity.** Ingen af dem har en
  adgangskode til databasen.
- **Én kæde pr. miljø.** Hver merge til `staging` bygger alle images og udruller staging.
  Bagefter får dev de samme images i samme rækkefølge, så dev altid kører det, staging kører.
  Når staging-smoke-testen er bestået, får prod de samme images.

## Bilag: hvor i koden

| Flow | API-endpoints | Web-appen |
| --- | --- | --- |
| 1. Et kald fra browseren | alle | `apps/web/src/lib/api/configure-transport.ts` |
| 2. Route guard | `GET /auth/me` | `apps/web/src/lib/auth/verify-session.ts` |
| 3. Refresh | `POST /auth/refresh` | `apps/web/src/lib/auth/refresh-session.ts` |
| 4. Log ind | `POST /auth/login` | `apps/web/src/features/auth/auth.functions.ts` |
| 5. Log ud | Ingen på denne enhed. `POST /auth/signout/all` for alle enheder, som ingen kalder endnu | `apps/web/src/features/auth/auth.signout.ts` |
| 6. Sign-up | `POST /auth/signup`, `POST /auth/signup/confirm`, `POST /auth/verify-email`. Koden sendes af `POST /otp-send` i Entra mail router, som kun Entra kalder | `apps/web/src/features/auth/auth.registration.ts` |
| 7. Adresse og bolig | `GET /address/search`, `POST /address/enrich` | `apps/web/src/features/onboarding/onboarding.functions.ts` |
| 8. OTP | `POST /onboarding/lead`, `POST /otp/send`, `POST /otp/verify` | `apps/web/src/features/onboarding/onboarding.functions.ts` |
| 9. Beregning og økonomitjek | `POST /onboarding/calculate`, `POST /onboarding/economic-check` | `apps/web/src/features/onboarding/onboarding.functions.ts` |
| 10. Onboarding gennemført | `POST /onboarding/create-account`, `POST /onboarding/confirm-account`, `POST /auth/verify-email` | Ingen endnu: den nye onboarding kalder dem ikke |
| 11. Skift e-mail | `PATCH /auth/email`, `POST /auth/email/confirm-current`, `POST /auth/email/confirm` | `apps/web/src/features/auth/auth.email-change.ts` |
| Skift telefonnummer (ikke et flow i dette dokument) | `PATCH /auth/phone`, `POST /auth/phone/confirm`. Koden sendes som SMS til det nye nummer | `apps/web/src/features/auth/auth.phone.ts` |
| 12. Skift adgangskode | `PATCH /auth/password` | `apps/web/src/features/auth/auth.password.ts` |
| 13. Password reset | `POST /auth/forgot-password`, `POST /auth/forgot-password/confirm`. Koden sendes af `POST /otp-send` i Entra mail router | `apps/web/src/features/auth/auth.reset.ts` |
| 14. Dashboard og profil | `GET /dashboard`, `GET` og `PATCH /person`, `GET /person/consents`, `PUT /person/consents/{type}` | `apps/web/src/features/dashboard/`, `apps/web/src/features/profile/` |

To endpoints bruges heller ikke af web-appen i dag: `GET /onboarding/result`, der henter den gemte
beregning fra flow 10, og `POST /calculators/refinancing`, der regner på de oplysninger, kunden
sender, og gemmer resultatet.

Den tekniske dokumentation, på engelsk, står i `docs/api/`. Start med
[`modules/auth.md`](api/modules/auth.md) og
[`shared/entra.md`](api/shared/entra.md). Mailen med Entras koder er beskrevet i
[`shared/email.md`](api/shared/email.md#the-entra-mail-router).
