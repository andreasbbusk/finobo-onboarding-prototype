# Sådan virker platformen

**Skrevet:** 24. september 2026 · **Gælder for:** `dev` og `staging`, som de kører i dag · **Målgruppe:** hele holdet

Dette dokument forklarer, hvordan platformen opfører sig efter flytningen fra Supabase til
Azure. Det handler om, hvad kunden oplever, og hvad der sker bag ved. Vil du se, hvilke
tjenester hvert flow kalder, og i hvilken rækkefølge, så står det i
[platform-flows.md](platform-flows.md). De tekniske detaljer står i koden og i
`docs/api/`.

## Hvad er ændret, og hvorfor

Før kørte login og database hos Supabase. Nu har vi vores egen backend, skrevet i .NET, og
den kører i Microsoft Azure. Tre ting er flyttet:

- **Backenden** er vores eget API. Al forretningslogik, alle regler om adgang og alle kald
  til andre tjenester ligger dér.
- **Login** håndteres af Microsoft Entra External ID. Entra opbevarer kundernes
  adgangskoder og udsteder de tokens, der viser, at en kunde er logget ind.
- **Databasen** er Azure Database for PostgreSQL. Den står i Azures datacenter i Vesteuropa,
  og API'et når den gennem vores eget private netværk i Azure. På `dev` og `staging` kan
  udviklerne også logge ind på den fra firmaets VPN.

Vi gjorde det for at eje hele kæden selv: én backend, ét sted med regler, og data i EU på en
platform, vi styrer.

## Sådan hænger det sammen

```mermaid
flowchart LR
    Browser["Kundens browser"] --> Web["Web-appen"]
    Web --> API["FinoboPlatform.Api"]
    API --> PG[("Postgres<br/>privat netværk")]
    API -.-> Entra["Microsoft Entra<br/>login og adgangskoder"]
    API -.-> Mail["Resend<br/>mail"]
    API -.-> SMS["inMobile<br/>SMS"]
    Entra -.-> Kunde["Kundens indbakke"]
```

Kunden taler kun med web-appen. Web-appen henter alt gennem API'et. **Kun API'et** taler med
databasen, med Entra og med mail- og SMS-tjenesterne. Web-appen kender hverken databasen
eller Entra og har ingen adgang til dem.

Kundedata ligger ét sted: i databasen. Adgangskoder ligger et andet sted: hos Entra. Vi
gemmer aldrig en adgangskode selv.

**Sådan virker "logget ind".** Når en kunde logger ind, giver Entra to tokens: et
`accessToken`, der gælder i cirka en time og et kvarter, og et `refreshToken`. Web-appen
lægger begge i httpOnly cookies i browseren, så sidens egen JavaScript ikke kan læse dem. Når
`accessToken` er ved at udløbe, henter web-appen automatisk et nyt i baggrunden. Kunden
mærker intet.

Koder på mail sender vi selv gennem Resend, fra to steder. API'et sender koden til skift af
e-mail. Entra mail router sender koderne til oprettelse og glemt adgangskode, som Entra laver.
SMS-koder sender vi gennem inMobile.

## Case for case

### Log ind

- **Hvad udløser det:** Kunden skriver e-mail og adgangskode på login-siden.
- **Hvad kunden ser:** Kunden lander på sit dashboard.
- **Hvad der sker bag ved:** API'et spørger Entra, om e-mail og adgangskode passer. Entra
  svarer med `accessToken` og `refreshToken`, og web-appen gemmer dem i cookies.

En kunde, der ikke har bekræftet sit telefonnummer, bliver sendt videre til onboardingen i
stedet for dashboardet. Dashboard og profil kræver et bekræftet nummer.

### Forkert adgangskode

- **Hvad udløser det:** Adgangskoden passer ikke.
- **Hvad kunden ser:** "Forkert e-mail eller adgangskode."
- **Hvad der sker bag ved:** Entra afviser. API'et giver den samme besked, uanset hvad
  Entra præcist svarede.

### Ukendt e-mail

- **Hvad udløser det:** Kunden skriver en e-mail, der ikke har en konto.
- **Hvad kunden ser:** Præcis det samme som ved forkert adgangskode: "Forkert e-mail eller
  adgangskode."
- **Hvad der sker bag ved:** Entra siger faktisk, at adressen ikke findes. API'et skjuler
  det med vilje.

**Hvorfor:** Hvis svaret var forskelligt, kunne hvem som helst finde ud af, hvilke
e-mailadresser der er kunder hos os. Det er en oplysning, vi ikke vil give væk.

### Oprettelse med kode på mail

Der er to veje til en konto: "Opret konto" fra login-siden og onboardingen. Begge bruger
den samme kode fra Entra. Onboardingen er beskrevet længere nede.

- **Hvad udløser det:** Kunden skriver fornavn, efternavn og e-mail og trykker "Opret konto".
- **Hvad kunden ser:** "Vi har sendt en 8-cifret kode til din mailadresse." Når koden er
  indtastet, er kunden logget ind.
- **Hvad der sker bag ved:** Vi gemmer navn og e-mail med det samme. Entra sender koden.
  Når koden passer, opretter Entra kontoen, og vi kobler den til kundens oplysninger.

Kunden vælger **ikke** en adgangskode ved oprettelsen. Systemet sætter en tilfældig
adgangskode, som ingen kender. Kunden er logget ind med det samme. For at logge ind igen
senere med e-mail og adgangskode skal kunden vælge sin egen adgangskode, enten under
profilen eller via "Glemt adgangskode".

Hvis adressen allerede har en konto, ser kunden: "Der findes allerede en konto med denne
mailadresse. Log ind i stedet." Her siger vi altså, at adressen findes. Det er bevidst,
fordi spørgsmålet ved oprettelse netop er, om adressen er ledig.

**Når noget går galt med koden:**

| Situation | Hvad kunden ser |
| --- | --- |
| Forkert kode | "Koden er forkert eller udløbet. Prøv igen." |
| Fem forkerte koder | Samme besked. Oprettelsen er brugt op, og kunden skal starte forfra |
| Mere end 15 minutter siden start | Samme besked, eller "Tilmeldingen er udløbet. Start forfra." |
| Kunden beder om en ny kode | "Vi har sendt en ny kode." |

Alle fejl med koden giver den samme besked. På den måde kan ingen udefra se, om de har
ramt en rigtig oprettelse. En ny kode giver ikke flere forsøg og ikke mere tid. De fem
forsøg og de 15 minutter gælder for hele oprettelsen.

Hvis kunden opgiver undervejs, bliver navn og e-mail liggende hos os som et lead, selvom der
ikke kom en konto.

### Telefon-bekræftelse med SMS-kode

- **Hvad udløser det:** Kunden skriver sit telefonnummer i onboardingen.
- **Hvad kunden ser:** "Vi har sendt en kode til …" og et felt til seks cifre.
- **Hvad der sker bag ved:** API'et sender en SMS-kode, der gælder i fem minutter. Når
  koden passer, får browseren et `phoneVerifiedToken`, der viser, at kunden har nummeret. Det
  gælder i en time.

Grænser, kunden kan ramme:

- Højst **tre koder** til samme nummer inden for fem minutter.
- Efter **fem forkerte koder** er nummeret låst i op til fem minutter: "For mange forkerte
  forsøg. Bestil en ny kode." En ny kode hjælper ikke, før de fem minutter er gået.
- Er `phoneVerifiedToken` over en time gammelt, skal nummeret bekræftes igen.

Der gemmes ikke noget i databasen i dette trin.

### Onboarding gennemført

Onboardingen er vejen fra "ukendt besøgende" til "kunde med konto og dashboard".

1. Kunden udfylder bolig, lån og kontaktoplysninger og bekræfter sit nummer med SMS-kode.
2. Kunden ser sit resultat.
3. Kunden trykker for at bekræfte sin e-mail. Nu gemmer vi alt, kunden har udfyldt,
   regner resultatet ud og gemmer det, og beder Entra sende en 8-cifret kode.
4. Kunden skriver koden. Entra opretter kontoen, vi kobler den til kundens oplysninger og
   markerer telefonnummeret som bekræftet og onboardingen som færdig.
5. Kunden ser "Din konto er oprettet." og er logget ind.

Koden følger de samme regler som ved almindelig oprettelse: fem forsøg og 15 minutter.
Kunden vælger heller ikke adgangskode her.

**Hvis noget fejler undervejs:**

- **Før kontoen findes** (trin 3): Det, der allerede er gemt, bliver liggende. Kunden ser
  "Kunne ikke oprette din konto. Prøv igen." og kan prøve igen. Onboardingen er stadig
  åben, så kunden kan gå den igennem igen.
- **Efter kontoen findes** (trin 4): Hvis koblingen eller markeringen fejler, sletter vi
  kontoen hos Entra igen med det samme. Kundens oplysninger, lån og mål bliver liggende hos
  os. Kunden ser en fejl og kan starte oprettelsen igen. Formålet er, at der aldrig står en
  halv konto tilbage, som kunden kan logge ind på, men ikke bruge.

Navnet skrives på kontoen hos Entra som det allersidste. Fejler det, bliver kontoen ikke
slettet. Kontoen virker uden navnet, og fejlen bliver meldt til os.

### Skift e-mail

- **Hvad udløser det:** En kunde, der er logget ind, skriver en ny e-mail på sin profil.
- **Hvad kunden ser:** "Vi har sendt en kode til din nuværende adresse." Efter den kode: "Vi
  har sendt en kode til din nye adresse." Efter den: "Din e-mailadresse er opdateret."
- **Hvad der sker bag ved:** Vi sender selv to 6-cifrede koder, først til den nuværende
  adresse og så til den nye. Den første beviser, at det er kunden, der beder om skiftet. Den
  anden beviser, at kunden ejer den nye adresse. Først når begge passer, ændrer vi adressen
  hos Entra og hos os.

Det er værd at vide:

- Hver kode gælder i 15 minutter, og kunden har fem forsøg pr. kode.
- Er adressen den samme som før, ser kunden: "Det er allerede din e-mailadresse."
- Bruger en anden konto allerede adressen, får kunden det først at vide efter koden: "E-mailadressen
  er allerede i brug."
- Kunden forbliver logget ind. Skiftet logger ingen enheder ud.
- Den gamle adresse kan stadig bruges til login i nogle minutter, mens Entra opdaterer sig.
  Det er Entras opførsel, ikke noget vi kan lukke.

### Skift adgangskode

- **Hvad udløser det:** En kunde, der er logget ind, vælger en ny adgangskode på sin profil.
- **Hvad kunden ser:** "Adgangskoden er opdateret." Kunden forbliver logget ind på den enhed,
  hvor skiftet skete.
- **Hvad der sker bag ved:** Vi logger kontoen ud på alle enheder, sætter den nye adgangskode
  hos Entra og logger kunden ind igen med den nye.

Kunden skal ikke skrive sin nuværende adgangskode. Den nye adgangskode skal have mindst 8
tegn og mindst tre af fire slags tegn: små bogstaver, store bogstaver, tal og symboler.

Går noget galt midt i skiftet, fortæller beskeden kunden, hvilken adgangskode der virker:
"Din adgangskode blev ikke ændret. Log ind igen med din nuværende adgangskode." eller
"Adgangskoden er opdateret. Log ind igen med din nye adgangskode."

### Glemt adgangskode

- **Hvad udløser det:** Kunden trykker "Glemt adgangskode" og skriver sin e-mail.
- **Hvad kunden ser:** "Vi har sendt en 8-cifret kode til din mailadresse." Kunden skriver
  koden og en ny adgangskode og er derefter logget ind.
- **Hvad der sker bag ved:** Entra sender koden. Når koden passer, logger vi kontoen ud på
  alle enheder, sætter den nye adgangskode og logger kunden ind.

Kunden ser det samme, uanset om adressen har en konto. For en ukendt adresse bliver der
ikke sendt nogen kode, og enhver kode giver "Koden virkede ikke. Tjek den, og prøv igen."
Grunden er den samme som ved login: Ingen skal kunne teste, hvem der er kunde.

Koden gælder i 15 minutter med fem forsøg. Afviser Entra den nye adgangskode, ser kunden:
"Adgangskoden blev afvist. Start nulstillingen forfra, og vælg en anden." Det er også her,
en kunde, der er oprettet uden adgangskode, vælger sin første.

### Log ud

- **Hvad udløser det:** Kunden trykker "Log ud".
- **Hvad kunden ser:** Kunden er logget ud på den enhed. Kundens andre enheder er stadig
  logget ind.
- **Hvad der sker bag ved:** Web-appen sletter `accessToken` og `refreshToken` fra browseren.
  Der kaldes hverken API'et eller Entra.

Entra kan ikke afbryde én enheds session, kun alle kontoens sessioner på én gang. Derfor
logger vi ud ved at slette tokens på enheden, og det er også sådan, Microsofts eget SDK gør.

Det betyder, at tokens bliver slettet, ikke tilbagekaldt. En kopi af dem, der er taget før
log ud, fx af skadelig software på enheden, virker stadig. `accessToken` virker, til det
udløber, op til en time og et kvarter. `refreshToken` kan fornyes igen og igen, indtil
kontoen logges ud på alle enheder, eller adgangskoden skiftes eller nulstilles. Den afvejning
er valgt bevidst (D178). Sidens egen JavaScript kan ikke læse de cookies, tokens ligger i.

### Log ud på alle enheder

- **Hvad udløser det:** Intet endnu. API'et har `POST /auth/signout/all`, men der er ingen
  knap til den i web-appen. Den kan bygges, når der er brug for den.
- **Hvad der sker bag ved:** Vi beder Entra om at afbryde alle kundens sessioner
  (`revokeSignInSessions`). Derefter sætter vi revocation floor i databasen. Alle
  `accessToken`s, der er udstedt før det tidspunkt, bliver afvist fra nu af.

Det sidste skridt er vigtigt. Entra kan stoppe `refreshToken`, men et `accessToken`, der
allerede er udstedt, ville ellers virke til det udløber, op til en time og et kvarter. Med
revocation floor stopper adgangen med det samme. Den eneste undtagelse er et token udstedt i
sekundet eller to lige før.

Skift af adgangskode og "Glemt adgangskode" logger stadig alle andre enheder ud på samme
måde.

### Sessionen forlænges automatisk

- **Hvad udløser det:** Kunden bruger siden, og `accessToken` har under et minut tilbage.
- **Hvad kunden ser:** Intet.
- **Hvad der sker bag ved:** Web-appen beder API'et bytte `refreshToken` til et nyt sæt
  tokens hos Entra. Entra giver et nyt `refreshToken` hver gang, og web-appen gemmer det nye.

Browseren husker `refreshToken`-cookien i op til 30 dage. Afviser Entra fornyelsen, fordi
kontoen er logget ud på alle enheder, eller adgangskoden er skiftet eller nulstillet et andet
sted, bliver kunden sendt til login.

### Når Entra, mail eller SMS er nede

| Hvad er nede | Hvad kunden ser | Hvad der sker bag ved |
| --- | --- | --- |
| Entra, ved login, oprettelse eller nulstilling | "Tjenesten er midlertidigt utilgængelig. Prøv igen om lidt." | Fejlen bliver meldt til os |
| Entra, når sessionen skal fornyes | Kunden bliver logget ud og skal logge ind igen | Fejlen bliver meldt til os |
| Entra, ved log ud på alle enheder | En fejl. Intet er afbrudt, og kunden kan prøve igen | Fejlen meldes til os |
| Mail til skift af e-mail | "Tjenesten er midlertidigt utilgængelig. Prøv igen om lidt." | Koden bliver ikke sendt, og skiftet udløber af sig selv |
| SMS | "Kunne ikke sende SMS-kode. Prøv igen." | Fejlen logges |

En fejl hos Entra bliver aldrig vist som "forkert adgangskode". Det er bevidst, så et nedbrud
ikke gemmer sig bag en besked, der lyder som kundens egen fejl.

Begrænser Entra selv antallet af forsøg, ser kunden "For mange forsøg. Vent et
øjeblik, og prøv igen."

### Log ind for medarbejdere

Findes ikke endnu. Der er forberedt plads til det i koden, men det er ikke sat op i noget
miljø. Medarbejdere kan ikke logge ind og se kundedata gennem platformen i dag.

### Grænser, kunden kan ramme

Ud over de fem forsøg pr. kode har API'et grænser for, hvor ofte samme netværksadresse må
prøve inden for 15 minutter:

| Handling | Grænse |
| --- | --- |
| Log ind | 20 |
| Opret konto | 15 |
| Onboarding: opret konto | 10 |
| Indtaste en mailkode (oprettelse, nulstilling, e-mail-skift) | 20 |
| Glemt adgangskode, send kode igen, skift e-mail | 5 |
| Send SMS-kode | 15 |
| Indtaste SMS-kode | 30 |

Rammer kunden en grænse, ser kunden "For mange forsøg. Vent et øjeblik, og prøv igen."
Grænserne er sat med luft, fordi mange mennesker kan dele én adresse, fx på en
arbejdsplads. Fornyelse af sessionen har ingen grænse.

## Data og sikkerhed

- **Data i EU.** Databasen, API'et og web-appen kører i Azures region i Vesteuropa.
- **Privat netværk.** API'et og migrator-jobbet når databasen gennem vores private netværk i
  Azure. Databasen tager også imod forbindelser fra firmaets VPN-adresse og ellers ikke fra
  internettet. På `prod` er VPN-adressen ikke nok: udvikleren skal først aktivere et midlertidigt
  medlemskab i Entra PIM.
- **Ingen adgangskoder hos os.** Kundernes adgangskoder ligger kun hos Entra. Databasen
  tager heller ikke imod adgangskoder: API'et logger ind med sin egen managed identity.
- **Hver kunde ser kun sine egne data.** Når en kunde, der er logget ind, henter sin profil, sit
  dashboard eller sine lån, gør API'et det som den kunde (RLS). Databasen selv
  tjekker, at hver række tilhører kunden. Så selv hvis der er en fejl i koden, der beder om
  forkerte rækker, udleverer databasen dem ikke. Dele af systemet arbejder før kunden har
  en konto, fx onboarding og login. De bruger backendens egne rettigheder og er beskyttet
  af koden og af vores tests.
- **Hvem har adgang til databasen.** API'et, migrator-jobbet og gruppen "Platform Developers"
  i Entra. En udvikler i gruppen logger ind på `dev` og `staging` fra firmaets VPN med sit
  Entra-login. Der er ingen adgangskode. På `prod` logger udvikleren ind som gruppen
  "Platform Prod Database", og kun efter at have aktiveret det medlemskab midlertidigt i PIM.
  Medlemskabet er ikke fast.

## Hvordan en ny version kommer ud

Hver udgivelse af API'et følger den samme rækkefølge:

1. Koden bygges til en pakke, som gemmes i vores register i Azure.
2. Databasen opdateres først.
3. API'et udrulles **kun**, hvis databaseopdateringen lykkedes.

På `dev` udrulles web-appen bagefter i samme omgang. På `staging` og `prod` er web-appen en
udgivelse for sig, som kun kører, når web-appens egne filer er ændret.

Starter en ny version ikke korrekt, kører den gamle videre.

| Miljø | Hvordan det udgives | Status i dag |
| --- | --- | --- |
| `dev` | Startes i hånden fra en valgt branch | Flyttet. Kører .NET-backend, Entra og Azure Postgres |
| `staging` | Automatisk, når der merges til `staging` | Flyttet 28. september 2026. Kører .NET-backend, Entra og Azure Postgres med sin egen Entra-opsætning og database |
| `prod` | Automatisk efter staging, når smoke-testen er bestået. Genbruger den pakke, der blev testet på staging | Flyttet. Kører .NET-backend, Entra og Azure Postgres med sin egen Entra-opsætning og database. Har rigtige brugere, og der kommer bookinger hver dag |

## Hvad er ikke klar endnu

- **Første besøg på dev er langsomt.** Dev slukker API'et, når ingen bruger det. Første kald
  efter en pause tager cirka 15 til 20 sekunder.
- **Koder på dev.** Dev kører i udviklingstilstand. Mangler nøglerne til SMS eller mail, bliver
  SMS-koder og koder til e-mail-skift skrevet i loggen i stedet for at blive sendt. Koder fra
  Entra kommer altid på mail.
- **"Opret konto" fra login-siden fører ikke til dashboardet.** Kunden har ikke bekræftet
  sit telefonnummer og bliver sendt til onboardingen. Onboardingen vil oprette en konto på
  samme e-mail og får at vide, at den allerede findes.
- **Nye kunder har ingen adgangskode.** De skal bruge "Glemt adgangskode" eller profilen, før
  de kan logge ind med adgangskode næste gang.
- **Grænserne tælles pr. kopi af API'et.** Kører der flere kopier på samme tid, bliver den
  reelle grænse tilsvarende højere.
- **Ingen knap til log ud på alle enheder.** Endpointet findes i API'et, men web-appen bruger
  det ikke endnu. Se "Log ud på alle enheder".
- **Ingen medarbejder-login.** Se ovenfor.
- **En hængende mail- eller SMS-tjeneste.** Hvis mail- eller SMS-tjenesten begynder at svare
  og så går i stå, kan kundens side hænge længe, før den giver op. Rettelsen
  er planlagt til efter migreringen (PLAT-449).
