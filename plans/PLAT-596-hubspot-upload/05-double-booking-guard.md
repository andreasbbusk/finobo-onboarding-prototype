# PLAT-596: double-booking-guard og forsøgslog

Svar på Renés kommentar til beslutning 10 i [plan.md](plan.md). Beslutningskolonnen er tom med vilje.

Kilder:

- v4 på commit `ddb4a33`. Stier er relative til v4-repoet og ligger under `server/features/meetings/`, medmindre andet står.
- Jira PLAT-543, PLAT-544, PLAT-596 og PLAT-601.
- HubSpots, PostgreSQLs og Microsofts offentlige docs.
- `apps/api` på denne branch.

Der er ikke kaldt noget HubSpot- eller Azure-API. "Uverificeret" betyder hverken dokumenteret eller målt.

## 1. De fire tilfælde

### Hvad HubSpot dokumenterer om book-kaldet

Det her gælder alle fire tilfælde.

- **Svarkoder.** Referencen for `POST /scheduler/2026-03/meetings/meeting-links/book` beskriver kun `200` og `default`. `default` er `Error` med `category`, `correlationId`, `message` og en valgfri `subCategory`. Der står intet om idempotency, dubletter, 409 eller en optaget tid ([create-meeting](https://developers.hubspot.com/docs/api-reference/2026-03/scheduler/meetings/create-meeting)). **Målt 2026-10-27:** svaret for en optaget tid følger ikke `Error`: det er 400 med `errorType: TIME_SLOT_NOT_AVAILABLE` og hverken `category` eller `subCategory`; rettet i #626.
- **Svarets indhold.** Svaret har `calendarEventId` og `contactId`, men intet møde-objekt-id.
- **Offline-booking.** Kan HubSpot ikke nå rådgiverens kalender, bookes mødet "offline" med `isOffline: true` og `calendarEventId: ""` ([guide, Offline Bookings](https://developers.hubspot.com/docs/api-reference/2026-03/scheduler/guide)). Så bliver ledigheden ikke tjekket mod kalenderen.
- **Ingen rescheduling.** API'et kan ikke flytte et møde (samme guide).
- **v4's tolkning af "optaget".** v4 læser en 4xx som "tiden er taget", når `subCategory` indeholder `NOT_AVAILABLE` eller `SLOT`, eller når beskeden siger "no longer available" eller "already booked" (`hubspotSchedulerClient.ts:248-262`). Den eneste konkrete værdi, `MeetingsBookingSchedulingError.SLOT_NOT_AVAILABLE`, står i en test-fixture (`hubspotSchedulerClient.test.ts:104-107`), ikke i et målt svar. Det målte svar står under *Svarkoder* ovenfor.
- **Dubletter i produktion.** PR #126 begrunder guarden med "duplicate HubSpot meetings for the same email and slot". HubSpot afviste altså ikke en booking nummer to af samme tid med samme e-mail, i hvert fald ikke i tiden mellem de to kald. Om prod-linket var personligt eller round robin, vides ikke. Default-slug'en `dsoerensen/selvbook-okonomitjek` er personlig (`server/platform/env/env.ts:164`).

### (i) Samme person, samme tid, to gange

Det kan være et dobbeltklik, en retry eller en anden fane.

- **HubSpot:** ingen garanti. Der er ingen idempotency-nøgle, og dubletterne i PR #126 er netop dette tilfælde.
- **v4:** lukket for samme e-mail og samme starttid.
  - Nøglen er `HMAC-SHA256(PII_VAULT_HMAC_KEY, "selvbook:<email>:<startMillisUtc>")` (`selvbookAttemptKey.ts:5-16`).
  - Rækken låses med `SELECT … FOR UPDATE` (`selvbookBookingAttempt.repository.ts:78-124`). Er den `succeeded`, returneres det gamle møde uden et nyt kald. Er den `pending` med en lease, der stadig gælder, svarer v4 "in progress".
  - Mangler HMAC-nøglen, bookes der uden guard (`procedures.ts:187-189`).
  - Klienten har desuden en ref-lås og `retry: false` (`client/src/features/leadBooking/useBookSelvbookMeeting.ts:29-31,59-62`). Det hører til frontend-udvikleren og er ikke en guard.
- **Jira:** krævet. PLAT-601: "a double submit creates one meeting". Løsningen beskrives som "Idempotent booking-attempt record like v4 selvbook_booking_attempt".
- **Til porten:** i Postgres låser `SELECT … FOR UPDATE` ingenting, når rækken ikke findes endnu. To samtidige første forsøg indsætter begge, og taberen får `23505` fra det unikke indeks. Den fejl skal mappes til "in progress" og ikke til en 500.

### (ii) Samme person, en anden tid, mens et møde allerede ligger forude

- **HubSpot:** intet dokumenteret. Hver booking er et nyt møde på kontakten.
- **v4:** ikke vogtet. Starttiden indgår i nøglen, så en anden tid tæller som et nyt forsøg ([01 §8](01-v4-hubspot-upload.md#8-møder-og-booking)).
- **Jira:** uklart.
  - PLAT-543 siger "reject double-books" uden at definere det.
  - PLAT-601 siger "block a second booking for the same contact/slot within a short window", hvilket kan læses som (i) alene.
  - Renés "Det skal ikke være mulig" kan dække (ii) (spørgsmål 1).
- **Aflysninger:** en aflysning via HubSpots mail ser vi ikke, for uploaden er envejs og har intet webhook. En lokal guard for (ii) spærrer derfor en person, der har aflyst, indtil mødetiden er passeret, medmindre guarden spørger HubSpot.

### (iii) To forskellige personer om samme rådgivertid

- **HubSpot:** kun HubSpot kender rådgiverens kalender, også de bookinger, der går uden om API'et.
  - At HubSpot afviser en optaget tid atomisk, er ikke dokumenteret.
  - Offline-bookinger tjekker slet ikke kalenderen.
  - Dubletterne i PR #126 tyder på et vindue, hvor to bookinger af samme tid begge går igennem. Det er uverificeret for to forskellige e-mails.
  - Ved et round robin-link er to bookinger af samme starttid lovlige, fordi de lander hos to forskellige rådgivere.
- **v4:** feltet indsnævres kun.
  - Book-stien afviser tiden, hvis en frisk månedscache (20 s) ikke har den (`hubspotSchedulerClient.ts:415-423`). Uden en frisk cache tjekkes der ikke.
  - En 4xx fra HubSpot bliver til "slot taken".
- **Jira:** ikke nævnt eksplicit.

### (iv) Timeout efter at HubSpot faktisk har booket, og brugeren prøver igen

- **HubSpot:** et nyt kald er en ny booking. Om HubSpot så afviser tiden som optaget, afhænger af (iii) og er uverificeret.
- **v4:** delvist dækket.
  - Book-POST'en har en timeout på 15 s (`hubspotSchedulerClient.ts:15`).
  - Ved timeout eller 5xx laver v4 én recovery-søgning på 3 s: contact search på e-mailen, associations og meetings batch read med match inden for ±60 s (`hubspotSchedulerClient.ts:342-393`, `hubspotMeetingLookup.ts:56-126`).
  - Search halter ("It may take a few moments", [search guide](https://developers.hubspot.com/docs/api-reference/search/guide)), så en kontakt, som bookingen selv har oprettet, findes måske ikke.
  - Uden et fund bliver rækken stående som `pending`. Efter leasen på 60 s sendes samme tid til HubSpot igen (`procedures.ts:107-114`, `selvbookBookingAttempt.repository.ts:96-101`).
  - Vælger brugeren en anden tid, er der ingen guard.
- **Jira:** PLAT-601's "a double submit creates one meeting" dækker en retry. PLAT-544 dækker timeouts.

## 2. Mulighederne

Diagrammet viser, hvor i book-stien hver mulighed virker. Numrene henviser til listen nedenfor.

```mermaid
flowchart TD
    Req(("POST book<br/>e-mail og starttid")) --> Key["nøgle: HMAC af e-mail<br/>plus starttid eller link"]
    Key --> Lock{"lås eller reservation<br/>nr. 1-6, 9, 10"}
    Lock -- "optaget" --> Busy["in progress eller<br/>det eksisterende møde"]
    Lock -- "fri" --> Pre{"forhåndstjek<br/>nr. 7 og 8"}
    Pre -- "har møde, eller tiden er væk" --> Stop["afvis"]
    Pre -- "intet" --> Book["POST meeting-links/book"]
    Book -- "200" --> Done["registrér booket"]
    Book -- "4xx" --> Rej["registrér afvist"]
    Book -- "timeout eller 5xx" --> Unk["ukendt: recovery-opslag"]
    Book -.->|"nedbrud efter HubSpots svar"| Unk
    Done --> Log[("forsøgslog")]
    Rej --> Log
    Unk --> Log
```

### Fælles for alle løsninger med en tabel

Det gælder nr. 1, 2, 4 med Postgres, 6 og 12a.

- **Ny tabel.** Det kræver en migration i `tools/FinoboPlatform.Migrator/Sql/Schema/`, `PolicyMatrix`/`PolicylessTables`, en re-scaffold af `PlatformDbContext.cs` og `Entities/` og drift-gaten ([03 §4](03-dotnet-integrationspunkter.md#4-baggrundsbehandling)). Runneren sætter selv forced RLS og backend-politikken på (`apps/api/AGENTS.md`, afsnittet Commands).
- **Nøgle.** Nøglen bør være en HMAC af den normaliserede e-mail, som i v4. En usaltet SHA-256 af en e-mail kan slås op med en ordbog. HMAC-nøglen bliver en ny vault-hemmelighed med en ny linje i `VaultSecretNameTests`. `HMACSHA256.HashData` bruges allerede i `Core/Auth/Proofs/OnboardingProofCodec.cs:209`.
- **Retention uden baggrundsjob.** Slet udløbne rækker i den skrivning, der starter et forsøg, som `AuthFlowRetention.DeleteExpiredAsync` gør (`Infrastructure/Persistence/Auth/AuthFlowRetention.cs:8-13`, kaldt fra `SignUpFlowRepository.cs:40`). v4 sletter ved mødestart + 24 t (`selvbookAttemptKey.ts:19-21`).
- **Ingen transaktion hen over HubSpot-kaldet.** En `PlatformScope` er én transaktion på én forbindelse (`docs/api/reference/rls-scope.md:8`), og poolen har 3 forbindelser pr. replika (`docs/api/reference/data-layer.md:32`). Tre samtidige bookinger på 15 s ville optage hele replikaens database. Formen er derfor:
  1. reservér i én kort transaktion,
  2. kald HubSpot uden transaktion,
  3. registrér udfaldet i en ny kort transaktion.

### 1. v4-formen: én række pr. nøgle med lease (plan 10a)

- **Hvad:** én række pr. HMAC(e-mail, starttid) med `status` (`pending`/`succeeded`/`failed`), en lease på 60 s og møde-id'et. Rækken tages med `insert … on conflict do nothing` og `select … for update` i en kort transaktion.
- **Lukker:** (i) under samtidighed. (iv) for samme tid, så længe leasen gælder, eller hvis recovery fandt mødet. Hverken (ii) eller (iii).
- **Nedbrud mellem HubSpot og egen række:** rækken står som `pending`, leasen udløber, og det næste forsøg booker igen. Det er det samme hul som (iv) i v4. Hullet kan lukkes ved at kræve et HubSpot-opslag, før en udløbet `pending` må bookes igen (fail-closed).
- **Flere replikaer:** ja.
- **Tabel og PII:** ja. Rækken holder kun HMAC'en og møde-id'et. `calendarEventId` er et Outlook-id på op til 512 tegn, og det er tomt ved offline-booking.
- **Genbrug:** ja, hvis nøglen også bærer meeting-linkets slug.
- **Indsats:** mellem.
- **For:** kendt fra v4, lille tabel.
- **Imod:** rækken overskrives, så den er ikke forsøgsloggen. Lukker ikke (ii).

### 2. Én række pr. forsøg, append-only (plan 10b)

- **Hvad:** én række pr. forsøg. Guarden læser den nyeste række for nøglen.
- **Lukker:** alene intet under samtidighed. To requests læser begge "ingen åben række" og indsætter begge. Med et partielt unikt indeks "højst én åben række pr. nøgle" (nr. 6) lukker den (i) og (iv) som nr. 1.
- **Nedbrud:** som nr. 1.
- **Flere replikaer:** ja, med indekset.
- **Tabel og PII:** ja. Tabellen vokser med hvert forsøg og holder samme felter som nr. 1 plus udfald og tider.
- **Genbrug:** ja.
- **Indsats:** mellem.
- **For:** rækkerne er selv forsøgsloggen, så PLAT-601 får én tabel til begge dele.
- **Imod:** den er kun en guard med indekset. Retention skal passe til loggens formål, ikke kun til guardens.

### 3. Ingen tabel: guard i hukommelsen og log eller PostHog (plan 10c)

- **Hvad:** en singleton med en `Lock` over en ordbog fra nøgle til tilstand, som fejer udløbne poster ved hver skrivning. Det er samme form som `InMemoryOtpAttemptStore` (`Infrastructure/Otp/InMemoryOtpAttemptStore.cs:9-13,47-65`), der registreres som singleton (`OtpStartup.cs:14-16`).
- **Lukker:** (i) og (iv) for samme tid, og (ii) hvis nøglen kun er kontakten. Det gælder kun inden for én proces, og kun så længe den lever.
- **Nedbrud:** tilstanden er væk, og et nyt forsøg efter en genstart booker igen.
- **Flere replikaer:** nej.
  - Staging og prod har `minReplicas 1`, men også `maxReplicas 10` og en `http-concurrency`-regel på 50 samtidige requests (`bicep/api.bicep:113-125`, `bicep/modules/container-app.bicep:86,252-258`). Scale-out sker altså automatisk under last, ikke kun når nogen beslutter det.
  - Dev skalerer til 0, og en ny revision starter med tom hukommelse.
  - N7 accepterede tilstand pr. replika for rate limits, fordi de er "approximate by design" (`docs/api/shared/rate-limiting.md:53-67`). En guard, der ikke må kunne omgås, lover noget, som flere replikaer bryder.
- **Tabel og PII:** ingen tabel. Data ligger kun i hukommelsen.
- **Genbrug:** ja, med samme forbehold.
- **Indsats:** lille.
- **For:** kræver ingen godkendelse og intet skema.
- **Imod:** garantien gælder kun én proces.

### 4. Klient-genereret idempotency key

- **Hvad:** webben sender en `Idempotency-Key`-header, en UUID pr. bookinghensigt ([IETF-draft](https://datatracker.ietf.org/doc/draft-ietf-httpapi-idempotency-key-header/)). API'et gemmer nøglen og svaret og afspiller svaret, når nøglen kommer igen.
  - HubSpot tager ingen nøgle, så den håndhæves kun hos os.
  - Kodebasen bruger allerede stabile nøgler udadtil: `EmailMessage.IdempotencyKey`, "mint it from something stable, never a timestamp" (`Core/Email/EmailMessage.cs:4-5`), og `OtpMail.IdempotencyKey` (`EntraMailRouter/OtpSend/OtpMail.cs:26-27`). De nøgler håndhæves af Resend, ikke af os.
- **Lukker:** dobbeltklik og netværks-retry af samme request i (i), og (iv) hvis klienten genbruger nøglen efter en timeout. Ikke en anden fane, som laver en ny nøgle, og hverken (ii) eller (iii).
- **Nedbrud:** et gemt "i gang" uden udfald er ukendt og kræver et recovery-opslag.
- **Flere replikaer:** kun hvis nøglerne ligger i Postgres. I hukommelsen er det som nr. 3.
- **Tabel og PII:** ja, hvis den skal holde på tværs af replikaer. Ellers nej.
- **Genbrug:** ja, mønsteret er generisk.
- **Indsats:** mellem. Det kræver en kontraktændring og arbejde hos frontend-udvikleren.
- **For:** et standardmønster.
- **Imod:** en server-afledt nøgle på e-mail og tid dækker (i) bedre, fordi den også fanger en anden fane, og booking har allerede en naturlig nøgle.

### 5. Postgres advisory lock plus et tjek

- **Hvad:** `pg_try_advisory_xact_lock(hashtextextended(key, 0))` serialiserer pr. nøgle på databaseserveren, og låsen slipper, når transaktionen slutter ([advisory locks](https://www.postgresql.org/docs/current/explicit-locking.html#ADVISORY-LOCKS)). Låsen gemmer intet, så tjekket skal læse noget varigt. Det kan være en egen række, men så er nr. 1 eller 6 enklere. Ellers er det HubSpot (nr. 7).
- **Lukker med HubSpot-tjek:** (i), (ii) og (iv) på tværs af replikaer, så langt HubSpot viser mødet. Ikke (iii).
- **Nedbrud:** transaktionen ruller tilbage, og låsen slipper. HubSpot har mødet, så det næste forsøgs tjek finder det, hvis associationen er synlig.
- **Flere replikaer:** ja.
- **Tabel:** nej, når tjekket går til HubSpot.
- **Genbrug:** ja.
- **Indsats:** mellem.
- **Imod:**
  - Låsen skal holdes hen over både tjekket og bookingen, op til 15 s + 3 s, i en åben transaktion. Det optager én af de 3 forbindelser pr. replika.
  - Ingen kode bruger advisory locks i dag. Funktionerne kan som standard kaldes af alle roller i Postgres, men det er ikke testet i rollemodellen.

### 6. Unikt partielt indeks på en booking-række

- **Hvad:** én række pr. booking med et partielt unikt indeks, fx `unique (contact_key, link_slug) where state in ('reserved', 'booked')`. Reservationen indsættes med `insert … on conflict do nothing` før HubSpot-kaldet og opdateres bagefter.
  - Mønstret findes allerede: `consent_policy_version_effective_from_active_uidx … where cancelled_at is null` (`tools/FinoboPlatform.Migrator/Sql/Schema/20260630000000_editable_consent_policy_version.sql:33-36`, `PlatformDbContext.cs:211-213`).
  - `on conflict` bruges i stedet for læs-så-skriv i `PersonProvisioner.cs:17-23` og `EnrichmentCacheRepository.cs:72-74`.
- **"Kommende" kan ikke stå i indekset.** Funktioner i et indeks skal være `IMMUTABLE`, og det er `now()` ikke ([CREATE INDEX](https://www.postgresql.org/docs/current/sql-createindex.html)). Et passeret møde skal derfor skifte tilstand, fx ved en sweep i samme skrivning.
- **Lukker:** (ii) og dermed også (i) under samtidighed. (iv) fail-closed, fordi reservationen står, til den er afklaret. (iii) kun for egne bookinger på et personligt link, og kun med et ekstra indeks på slug og starttid. Aldrig for bookinger uden om API'et.
- **Nedbrud:** reservationen står og spærrer personen, til den afklares med et HubSpot-opslag eller udløber.
- **Flere replikaer:** ja.
- **Tabel og PII:** ja. Rækken holder HMAC, slug, starttid og møde-id.
- **Genbrug:** passer godt til et permanent `Meetings`-modul.
- **Indsats:** mellem.
- **For:** databasen håndhæver reglen.
- **Imod:** den ser ikke aflysninger i HubSpot og spærrer personen til mødetiden, medmindre en konflikt slås op i HubSpot.
- **Variant uden ny tabel:** en kolonne på `platform.person`. Den holder ikke her:
  - `create-account` opretter en ny person-række pr. gennemløb (`Core/Modules/Onboarding/OnboardingService.cs:35,50`).
  - `person.email` er ikke unik (D143, `docs/decisions.md:45`).
  - Med beslutning 6a kommer e-mailen fra body, så bookingen kan ikke pege på én bestemt række.

### 7. HubSpot-forhåndstjek af kontaktens kommende møder

- **Hvad:** før bookingen gennemløbes tre opslag. Det er v4's recovery-kæde (`hubspotMeetingLookup.ts:56-126`), brugt før bookingen i stedet for efter.
  1. Kontaktens id: `GET /crm/v3/objects/contacts/{email}?idProperty=email`, et direkte opslag (plan, beslutning 5), eller search.
  2. `GET /crm/v4/objects/contacts/{id}/associations/meetings`.
  3. `POST /crm/v3/objects/meetings/batch/read` med `hs_meeting_start_time` og `hs_meeting_outcome`.
- **Lukker:** (ii) og (iv) sekventielt, også for møder, der er booket uden om API'et. Tjekket ser aflysninger, hvis `hs_meeting_outcome` bliver `CANCELED`. Værdierne og deres casing er uverificerede ([meetings guide](https://developers.hubspot.com/docs/api-reference/2026-03/crm/activities/meetings/guide)). Ikke (i) under samtidighed, for to requests ser begge "intet møde" (TOCTOU), så det kræver en lås (nr. 5, 9 eller 10). Ikke (iii).
- **Forsinkelse og grænser:** search halter, og search-endpoints er begrænset til "five requests per second per account" ([search guide](https://developers.hubspot.com/docs/api-reference/search/guide)). Den grænse deles med uploadens search før hver skrivning (beslutning 5). `idProperty`-opslaget og associations går uden om search-indekset. Om associationen findes, når book-svaret kommer, er uverificeret.
- **Scopes:** `crm.objects.contacts.read` dækker contact-opslaget og meetings batch read. Associations-læsningen er uverificeret (plan §5).
- **Latens:** tre kald i træk før hver booking. v4 giver samme kæde 3 s (`hubspotSchedulerClient.ts:16`).
- **Nedbrud:** den sikreste af alle muligheder. HubSpot er sandheden, så det næste forsøg ser mødet.
- **Flere replikaer:** ja for selve tjekket, men ikke for samtidige requests.
- **Tabel og PII:** ingen tabel og ingen ny lagring.
- **Genbrug:** god, fordi den kun kræver e-mailen.
- **Indsats:** mellem.
- **Imod:** det skal afgøres, hvilke møder der tæller (spørgsmål 1). Eksisterende kunder kan have andre møder med Finobo.

### 8. Gentjek af ledighed lige før booking

- **Hvad:** et frisk `GET …/availability-page/{slug}` lige før POST'en. v4 bruger kun en cache på 20 s, hvis den findes (`hubspotSchedulerClient.ts:415-423`).
- **Lukker:** intet under samtidighed (TOCTOU). Gentjekket indsnævrer (iii) og forældede tider i UI'et og giver en bedre fejltekst. Det hjælper måske på (iv) for samme tid, hvis HubSpot allerede viser tiden som optaget. Det er uverificeret, jf. PR #126.
- **Tabel:** nej.
- **Indsats:** lille, men det koster ét ekstra kald pr. booking (månedens tider).

### 9. Lås pr. nøgle i processen (`SemaphoreSlim`)

- **Hvad:** en `SemaphoreSlim` pr. nøgle, eller én `Lock` over en ordbog. Mønstret findes allerede: `RaadtilboligAccessTokens` gater med en `SemaphoreSlim` og læser igen inde i gaten (`Infrastructure/Raadtilbolig/RaadtilboligAccessTokens.cs:20,33-43`).
- **Lukker:** alene kun vinduet med samtidige requests, for låsen husker intet bagefter. Sammen med nr. 7 lukker den (i), (ii) og (iv) på én replika.
- **Ved scale-out:** to replikaer har hver sin lås. Ingress fordeler requests, så to samtidige requests for samme nøgle kan lande på hver sin replika og begge komme igennem. Container Apps har session affinity via en cookie i single revision mode ([sticky sessions](https://learn.microsoft.com/en-us/azure/container-apps/sticky-sessions)). Men det er web-serveren, ikke browseren, der kalder API'et (`bicep/api.bicep:129-130`), så cookien skulle føres med igennem.
- **Nedbrud:** låsen forsvinder med processen, uden skade.
- **Tabel:** nej.
- **Indsats:** lille.

### 10. Azure Blob lease

- **Hvad:** én blob pr. nøgle med en lease på 15-60 s eller uendelig ([Lease Blob](https://learn.microsoft.com/en-us/rest/api/storageservices/lease-blob)). Blob-indholdet kan bære tilstanden, og en lifecycle-regel kan slette blob'en.
- **Lukker:** som nr. 5, en lås, der stadig kræver et tjek. Bruges indholdet som tilstand, lukker den som nr. 1.
- **Nedbrud:** leasen udløber.
- **Flere replikaer:** ja.
- **Tabel og infrastruktur:** ingen tabel, men ny infrastruktur. Der er ingen storage account i `bicep/` i dag, og det kræver et SDK, en managed identity-rolle og 2-3 Storage-kald pr. booking. Blob-navnene skal være HMAC'er.
- **Indsats:** stor i forhold til gevinsten.
- **Imod:** det er en tabel i et andet lager, uden RLS, matrix-tests og scaffold-gate.

### 11. Service Bus duplicate detection eller sessions

- **Duplicate detection:**
  - Findes i Standard og Premium, ikke i Basic. Vinduet er 20 s til 7 dage, default 10 min.
  - En dublet "reports the message as accepted (the send operation succeeds), but the newly sent message is instantly ignored and dropped" ([duplicate detection](https://learn.microsoft.com/en-us/azure/service-bus-messaging/duplicate-detection)).
  - Afsenderen får altså ikke at vide, at beskeden var en dublet, og API'et kan ikke svare brugeren "allerede booket".
- **Sessions:** serialiserer pr. `SessionId`, men kun for en consumer bag køen.
- **Passer booking i en kø?** Nej.
  - Brugeren venter på "booket" eller "tiden er taget", og PLAT-544 kræver lav latens.
  - En kø gør svaret asynkront, så UI'et skal polle, og fejlen kommer sent.
  - Køen passer derimod til contact-uploaden (beslutning 2) og eventuelt til PATCH'en med `Diamant: Selvbook` efter booking (PLAT-600).
- **Tabel og infrastruktur:** ingen tabel, men ny infrastruktur.
- **Indsats:** stor.

### 12. Kombinationer

Nr. 5 er allerede en kombination af lås og HubSpot-tjek. To andre:

- **12a, Postgres:** én tabel med én række pr. forsøg (nr. 2) og et partielt unikt indeks over åbne tilstande pr. kontakt og link (nr. 6). Nøglen afledes på serveren.
  - Lukker (i), (ii) og (iv) under samtidighed og på tværs af replikaer.
  - (iii) overlades til HubSpot og nr. 8.
  - Ved en konflikt eller en ukendt reservation slås HubSpot op (nr. 7), så aflysninger og timeouts bliver afklaret.
  - Rækkerne er også forsøgsloggen.
  - Kræver en ny tabel.
- **12b, uden tabel, én replika:** en lås pr. nøgle i processen (nr. 9), HubSpot-tjekket (nr. 7) og en kort cache i hukommelsen over netop bookede nøgler (nr. 3). Cachen dækker tiden, før associationen er synlig.
  - Lukker (i), (ii) og (iv) på én replika.
  - Ved scale-out genåbnes (i) og (ii) for samtidige requests, der lander på hver sin replika.
  - Loggen er en log-linje og PostHog.

### Muligheder

Ingen af mulighederne lukker (iii) for bookinger uden om API'et. Det kan kun HubSpot.

| #   | Mulighed                                                      | Lukker under samtidighed                                | Flere replikaer        | Ny tabel?                  | Indsats            | Beslutning |
| --- | ------------------------------------------------------------- | ------------------------------------------------------- | ---------------------- | -------------------------- | ------------------ | ---------- |
| 1   | v4-formen: én række pr. nøgle med lease (plan 10a)            | (i), (iv) for samme tid                                 | ja                     | ja                         | mellem             |            |
| 2   | én række pr. forsøg, guard læser seneste (plan 10b)           | alene intet. Med indeks fra nr. 6: (i), (iv)            | ja, med indeks         | ja                         | mellem             |            |
| 3   | guard i hukommelsen plus log eller PostHog (plan 10c)         | (i), (iv), evt. (ii), kun i én proces                   | nej                    | nej                        | lille              |            |
| 4   | klient-genereret `Idempotency-Key`                            | dobbeltklik og retry i (i), (iv) hvis nøglen genbruges  | kun med tabel          | ja, for flere replikaer    | mellem + frontend  |            |
| 5   | advisory lock plus HubSpot-tjek                               | (i), (ii), (iv), så langt HubSpot viser mødet           | ja                     | nej                        | mellem             |            |
| 6   | partielt unikt indeks på en booking-række                     | (i), (ii), (iv) fail-closed                             | ja                     | ja                         | mellem             |            |
| 7   | HubSpot-forhåndstjek alene                                    | ingen under samtidighed. Sekventielt (ii), (iv)         | ja, kun sekventielt    | nej                        | mellem             |            |
| 8   | gentjek af ledighed før booking                               | ingen. Indsnævrer (iii)                                 | ikke relevant          | nej                        | lille              |            |
| 9   | lås pr. nøgle i processen                                     | alene intet varigt. Med nr. 7: (i), (ii), (iv)          | nej                    | nej                        | lille              |            |
| 10  | Azure Blob lease                                              | som nr. 5, kræver et tjek                               | ja                     | nej, men ny storage account | stor              |            |
| 11  | Service Bus duplicate detection eller sessions                | passer ikke til synkron booking                         | ja                     | nej, men ny infrastruktur  | stor               |            |
| 12a | forsøgsrækker, partielt unikt indeks og HubSpot ved konflikt  | (i), (ii), (iv). (iii) via HubSpot                      | ja                     | ja                         | mellem til stor    |            |
| 12b | lås i processen, HubSpot-tjek og kort cache                   | (i), (ii), (iv) på én replika                           | nej                    | nej                        | mellem             |            |

## 3. Forsøgsloggen (PLAT-601)

DoD for PLAT-596 siger "booking attempts logged". PLAT-601 siger "every attempt is queryable".

### Log-linje til Log Analytics

- **Indhold:** én linje pr. forsøg med en fast skabelon, `Information` ved succes og `Warning` ved fejl. Felterne er udfald (fx booket, afvist, tiden taget, timeout, 5xx, fundet ved recovery, in progress, dublet), fase, HTTP-status, HubSpots `category`/`subCategory`, varighed og eventuelt et tilfældigt forsøgs-id. En optaget tid har ingen af de to felter, kun `errorType`, som felterne ikke dækker ([målt 2026-10-27](#hvad-hubspot-dokumenterer-om-book-kaldet)).
- **Ingen identifikatorer:** ingen e-mail, navn, telefon, contact-id, møde-id eller mødetid (plan §3, "Logning"). Vores egne linjer bliver breadcrumbs i Sentry (`docs/api/shared/telemetry/sentry/README.md:119,124-127`), og scrubberen ser ikke beskedteksten.
- **Søgbarhed:** linjerne kan søges med `ApiLogs` (`docs/api/shared/telemetry/logging.md:34-35`) i 30 dage (`bicep/modules/log-analytics.bicep:11`). De kan svare på "hvor mange fejlede i går", men ikke på "hvad skete der med denne persons booking".
- **Indsats:** lille.

### PostHog-event

- **v4:** sender kun ved fejl, `calculator_meeting_booking_failed` med `reason`, og kun når browseren har sendt et distinct id (`captureMeetingBookingFailed.ts:18-19`).
- **.NET:** onboarding-events bruger det verificerede telefonnummer som distinct id (`docs/api/shared/telemetry/analytics.md:32-33`). Med beslutning 6a har booking ingen proof, så det id er der ikke.
- **Tab:** eventet går tabt uden token (null-klient), og fejl sluges (`docs/api/shared/telemetry/analytics.md:18-24`).
- **Kontrakttest:** nye eventnavne skal pinnes i `CrossLanguageContractTests`.
- **Søgbarhed:** pr. person og i funnels, men samtykke- og konfigurationsafhængigt.
- **Indsats:** lille.

### Tabel

- **Indhold:** forsøgsrækkerne fra nr. 2 eller 12a, eller en separat logtabel.
- **Søgbarhed:** pr. kontakt ved at HMAC'e e-mailen. Rækkerne overlever genstart, og retention vælges frit.
- **PII:** data er pseudonyme, og en HMAC er stadig persondata under GDPR.
- **Godkendelse:** kræver en ny tabel.

### Samme som guarden, eller separat?

Det afhænger af guarden:

- En guard med én række pr. forsøg (nr. 2 og 12a) er selv loggen.
- En guard med én række pr. nøgle (nr. 1), i hukommelsen (nr. 3) eller via HubSpot (nr. 7) kræver en separat log, dvs. en log-linje, PostHog eller begge.

v4 havde tre spor: attempt-rækken, der overskrives, `error_logs` (90 dage) og PostHog ([01 §8](01-v4-hubspot-upload.md#8-møder-og-booking)).

## 4. Åbne spørgsmål

1. **Omfanget af (ii).** Dækker "Det skal ikke være mulig" også, at en person ikke kan have to kommende møder? Gælder det pr. meeting link eller på tværs af alle møder med Finobo? Og skal brugeren se en fejl eller det eksisterende møde?
2. **Rebooking efter aflysning.** Skal en person, der har aflyst via HubSpots mail, kunne booke igen før den oprindelige mødetid? Det afgør, om en lokal guard skal spørge HubSpot ved en konflikt.
3. **Hvad HubSpot afviser.** Hvad gør HubSpot ved en optaget tid? Et forsøg i sandbox `149352178` kan afgøre (i) og (iii) og vise status og `subCategory`: to bookinger af samme tid, med samme og med forskellige e-mails, både sekventielt og samtidigt. Forsøget kræver Renés go til at skrive i sandboxen. **Delvist besvaret 2026-10-27:** samme kontakt kan få to møder på samme tid hos to rådgivere, en optaget tid hos samme rådgiver giver 400 `errorType: TIME_SLOT_NOT_AVAILABLE` uden `subCategory`, og to samtidige bookinger af samme tid fik begge 200 hos samme rådgiver (plan §6, 2026-10-28).
4. **Linktype.** Er sandbox- og prod-linket personligt eller round robin? Ved round robin er to bookinger af samme starttid lovlige, og en guard med tiden i nøglen ville afvise dem.
5. **Søgbarhed.** Betyder "every attempt is queryable" tal i Log Analytics eller opslag pr. person? Opslag pr. person kræver en identifikator, altså en tabel eller PostHog.
6. **Retention.** Hvilken retention, hvis det bliver en tabel? v4 bruger mødestart + 24 t for guarden, og en forsøgslog skal måske leve længere.
7. **Spærring i en andens navn.** Med beslutning 6a kommer e-mailen fra body. En guard for (ii) på kontakten lader derfor enhver, der kender en e-mail, booke først og spærre ejeren. Er det acceptabelt, når 6a i forvejen lader alle booke i en andens navn?
8. **HMAC-nøglen.** Får `Meetings` en egen vault-hemmelighed til HMAC'en? v4 holdt nøglen adskilt fra andre fingerprints (`selvbookAttemptKey.ts:4`).
9. **Tilstand pr. replika.** Gælder N7's accept af tilstand pr. replika også guarden, når staging og prod skalerer automatisk op til 10 replikaer ved 50 samtidige requests?
