# PLAT-596 HubSpot-Upload: plan

Plan og arbejdsordre til René, 2026-10-14. Beslutningerne er truffet (§3). Intet er bygget, og ingen slice
starter før Renés go på §4. Kilder: [01](01-v4-hubspot-upload.md) (hvad v4 sender), [02](02-mcp-sandbox-adgang.md)
(sandbox-adgang), [03](03-dotnet-integrationspunkter.md) (hvor uploaden sætter sig i .NET-API'et),
[04](04-levering-service-bus.md) (levering via Service Bus) og [05](05-double-booking-guard.md) (double-booking).
"Målt" betyder læst i prod-portalen `144844872` den 2026-10-14, kun læsning. Scopes er læst i HubSpots API-reference.

## 1. Formål og afgrænsning

HubSpot-Upload er en envejs push fra .NET-API'et til HubSpot. Kontakten oprettes eller opdateres (contact), og et
møde bookes via Scheduler API'et, præcis som v4 gør. Ingen HubSpot-værdi (lead status, owner, deal stage, lifecycle)
bliver tilstand i platformen, og der er intet webhook ind. En rigtig sync er ikke realistisk i portalens nuværende
struktur. Læsninger uden at være sync: Scheduler-tiderne, search før hver skrivning (beslutning 5 og 8) og
aflysningstjekket ved booking (beslutning 10).

Uploaden er midlertidig, indtil HubSpot er ryddet op, og en rigtig sync bygges. Den slettes ved at fjerne
`FinoboPlatform.HubSpotUpload`, dens registreringslinje i `Program.cs` og Service Bus-ressourcerne. Kaldestederne
falder tilbage til null-porten (§3, rutinevalg). `Meetings` og HubSpot-transporten er permanente (beslutning 11b).

Uden for uploaden: deals, notes og associations (dem laver portal-workflows og Scheduler selv,
[01 §5](01-v4-hubspot-upload.md#5-associations)). Det samme gælder v4's krydstjek-job, burst-alarmer, bank-option-
læsningen (kald #11), legacy-`submitLead`, `x1_produkt_*`-mapperen og service-token-formålet `hubspot_sync`, som
autentificerer kald *ind* ([03 §6](03-dotnet-integrationspunkter.md#6-hubspot_sync-service-token-formålet)).

| Gruppe                                                | Jira                                             | Indhold                                                                                                                      |
| ----------------------------------------------------- | ------------------------------------------------ | ---------------------------------------------------------------------------------------------------------------------------- |
| Uploaden                                              | PLAT-540, PLAT-599, PLAT-600, PLAT-602           | lead ved OTP verify, attribution, konverteringspunkt efter booking, testtilgang                                              |
| Møder, eget permanent `Meetings`-modul (beslutning 11b) | PLAT-542, PLAT-543, PLAT-544, PLAT-601           | ny API-overflade. Der findes ingen møde-kode i dag ([03 §2](03-dotnet-integrationspunkter.md#2-hvor-lead-data-opstår-i-dag)) |
| Tilstødende, ikke uploaden                            | PLAT-466, PLAT-539, PLAT-541, PLAT-546, PLAT-554 | motoren (egen integrationsbranch), OTP-hærdning, web-ledninger, PostHog-events via `IAnalyticsClient`                        |

## 2. Hvad v4 gør, kort

Detaljer og kodehenvisninger står i [01](01-v4-hubspot-upload.md).

- v4 skriver kun **contact** (search på e-mail, derefter POST eller PATCH) og booker via
  `POST /scheduler/2026-03/meetings/meeting-links/book`. Deal og lifecycle kommer fra workflows, der reagerer på
  `konverteringspunkt__c`.
- Samme kontakt skrives op til fire gange: initial lead på trin 3a (før OTP, uden telefon), telefon efter OTP,
  `Diamant: Selvbook` efter booking og Diamant/Nej på trin 4. Hver payload er delvis med sin egen search.
- Identiteten er kun e-mail, og intet HubSpot-id gemmes. Search er eventually consistent.
- Ved update fjernes 13 first-touch-nøgler, hvis de har en værdi. `utm_*__c` overskrives, og et genbesøg sætter
  `konverteringspunkt__c` tilbage til `Omlægningsberegner_v5`.
- Fejl rammer ikke brugeren. De lægges i `failed_leads` (fuld payload, ukrypteret, slettes aldrig) og gensendes af en
  cron hvert 15. minut, højst 6 gange. Contact-kaldene har ingen timeout.
- Booking-guarden er en HMAC over e-mail og starttid med én overskrevet række pr. nøgle. Serveren tjekker ikke OTP,
  så e-mail alene autoriserer. Alle påkrævede samtykker besvares `consented: true`.
- **Beta = prod**: samme token, portal og database, og siden PR #129 er der ingen test-gating.

## 3. Beslutninger

René har truffet alle 13 den 2026-10-14. Hans tekst står uændret i beslutningskolonnen. Hvor en beslutning først
blev endelig senere samme dag, står det endelige efter **Afgjort 2026-10-14**. "Ny tabel: ja" betyder, at tabellen
kræver Renés godkendelse, før den bygges.

| #   | Spørgsmål                                                                          | Evidens                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                        | Muligheder                                                                                                                                                                                                                                                                                                                                                                                                                                         | Ny tabel?                                      | Beslutning                                                                                                                                                                                                            |
| --- | ---------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| 1   | Hvor bor koden?                                                                    | [03, isolering](03-dotnet-integrationspunkter.md#muligheder-for-isolering), [03 §1](03-dotnet-integrationspunkter.md#1-modullayout-og-layering-reglen). Der er intet event- eller decorator-lag. Uploaden kaldes som en port fra `OtpService` og senere `OnboardingService`                                                                                                                                                                                                                                                                                                                                                                                    | **A** eget projekt `FinoboPlatform.HubSpotUpload` som `FinoboPlatform.Email`, med porten i `Core`. Det slettes samlet, men kræver linjer i `FinoboPlatform.slnx`, `Dockerfile` og `LayeringTests`. **B** mapper i `Core`/`Infrastructure`/`Api` som Raadtilbolig. Ingen csproj-ændring, men koden ligger spredt over tre projekter                                                                                                                 | A nej, B nej                                   | A                                                                                                                                                                                                                     |
| 2   | Levering og fejl                                                                   | v4 bruger en efter-fejl-kø og cron ([01 §6](01-v4-hubspot-upload.md#6-fejladfærd)). .NET har ingen kø eller `BackgroundService`, og fire-and-forget efter svaret er fravalgt (`docs/api/shared/service-tokens.md:56`). Dev skalerer til 0, staging har 1 replika ([03 §4](03-dotnet-integrationspunkter.md#4-baggrundsbehandling)). v4's retry kan overskrive en nyere Selvbook ([01, spm. 6](01-v4-hubspot-upload.md#åbne-spørgsmål))                                                                                                                                                                                                                         | **C** inline best-effort: timeout og bred catch, og en fejl logges uden genforsøg. **D** outbox i `platform` plus afsender: overlever udfald, men kræver migration, RLS-matricer, scaffold-gate, ordning og retention. **E** v4-formen med efter-fejl-kø og cron: samme tabelkrav, og PII i køen skal krypteres og have retention                                                                                                                  | C nej, D ja, E ja                              | Kan man ikke bruge Azure Service Bus til denne kø, og så have ne Azure Function til at læse på køen? Hvis uploaden fejler, retryer den. Efter X fejl ryger de i Dead-letter? **Afgjort 2026-10-14:** Azure Service Bus **Standard** med sessions (`SessionId` er en hash af e-mailen). Consumeren er en `ServiceBusSessionProcessor` inde i API'et i `FinoboPlatform.HubSpotUpload`, ikke en Azure Function, der ville kræve ny deploy-vej, storage-konto og subnet og mangler en Sentry-pakke i repoets version ([04 §2](04-levering-service-bus.md#2-consumer-tre-måder-at-læse-køen)). Backoff med stigende ventetid sker i handleren, mens session-låsen holdes og fornyes. `MaxDeliveryCount` 6 som v4, derefter dead-letter. En `409` på create er transient: samme besked prøves igen med en frisk search. En dead-letter blokerer ikke kontaktens senere beskeder. Alarm på dead-letter-antallet plus en Sentry-event uden identifikatorer. En fejlet enqueue logges til Sentry, og brugeren fortsætter. Ingen outbox. Dead-letter-retention 30 dage (§4.6). Ca. $30/md for tre miljøer |
| 3   | Hvornår oprettes lead'et?                                                          | v4 opretter på 3a før OTP ([01 §2](01-v4-hubspot-upload.md#2-trigger-kort)), mens PLAT-540 siger "on OTP verify". I .NET kommer kontakt og attribution allerede med i `POST /otp/verify` (`VerifyOtpLead`), men de kasseres. Bolig og lån kommer først ved `create-account`, som ingen attribution har ([03 §2](03-dotnet-integrationspunkter.md#2-hvor-lead-data-opstår-i-dag)). `OtpService.Verify` er synkron og uden I/O i dag                                                                                                                                                                                                                             | **a** ved verify, opdateret ved `create-account`/`economic-check`. **b** før OTP som v4: nyt kald fra webben, og uverificerede kontakter havner i HubSpot. **c** kun ved `create-account`: attribution skal bæres videre                                                                                                                                                                                                                           | a nej, b nej, c måske (attribution i Postgres) | Det skal fortsætte som den nuværende laaneberegner, så der skal bare laves de samme kald på samme tidspunkter.                                                                                                        |
| 4   | Hvilken portal skriver hvert miljø til, og hvordan holdes beta ude af prod-KPI'er? | v4 beta = prod ([01 §7](01-v4-hubspot-upload.md#7-miljøer-og-test-trafik)). Portalen afgøres af nøglen i vaultet, ikke af miljønavnet. Dev og alle previews deler ét vault (D181, [03 §5](03-dotnet-integrationspunkter.md#5-konfiguration-pr-miljø)). Epic-titlen siger "real leads on beta", men DoD forbyder påvirkning af prod-KPI'er                                                                                                                                                                                                                                                                                                                      | **a** dev og staging får sandbox-nøglen, og prod-vaultet får prod-nøglen senere. Beta-leads når aldrig salg. **b** beta skriver til prod med en testmarkering, og prod-workflows udelukker markerede kontakter. Det kræver ændringer i prod-portalen. **c** beta skriver intet (null-klient), og kun dev og previews rammer sandboxen. Tillæg til alle tre: en portalvagt, der sammenligner `HubSpot:PortalId` med `/account-info/2026-03/details` | nej                                            | local, dev og beta skriver til sandbox, prod skriver til prod                                                                                                                                                         |
| 5   | Identitet og dedupe                                                                | v4 søger før hver skrivning og gemmer intet id ([01 §4](01-v4-hubspot-upload.md#4-dedup-og-identitet)). Search halter fra 30 s til minutter, og en miss giver create på en eksisterende e-mail og en 409 ([01, spm. 7](01-v4-hubspot-upload.md#åbne-spørgsmål)). HubSpot dokumenterer `GET` og `PATCH /crm/v3/objects/contacts/{email}?idProperty=email` som direkte opslag uden om search-indekset. Konsistensen er ikke dokumenteret                                                                                                                                                                                                                         | **a** port search plus create/PATCH. **b** opslag og PATCH via `idProperty=email`, create kun ved 404. **c** gem contact-id fra create og PATCH på id, enten i proof-cookien eller i Postgres. **d** batch upsert med `idProperty`; siden nævner ikke e-mail, så det er uverificeret                                                                                                                                                               | a, b, d nej. c: cookie nej, Postgres ja        | Det skal bare fungerer som det gør i dag i Laaneberegneren. søg før hver skrivning uden at gemme id.                                                                                                                  |
| 6   | Hvem må opdatere en kontakt og booke?                                              | v4: e-mail alene, og `bookSelvbookMeeting` har intet OTP-tjek på serveren ([01, spm. 4](01-v4-hubspot-upload.md#åbne-spørgsmål)). I .NET bærer `PhoneVerifiedProof(Phone, ExpiresAt)` kun telefonen og gælder 1 time (`OtpPolicy.PhoneVerifiedTtl`). En guard er en policy (`apps/api/AGENTS.md`, regel 6)                                                                                                                                                                                                                                                                                                                                                     | **a** port tro: e-mail i body. **b** `.RequirePhoneVerifiedProof()` på booking og alle opdateringer, med e-mail stadig fra body. **c** som b, men e-mailen fra verify bindes ind i proof'en, så en proof kun kan skrive til sin egen kontakt                                                                                                                                                                                                       | nej                                            | a. **Ændret 2026-10-26 (PLAT-697):** b for booking: `POST /meetings/book` kræver den telefonverificerede proof, og telefonnummeret tages fra proof'en. E-mailen kommer stadig fra body'en (se 9). |
| 7   | Må et genbesøg nulstille `konverteringspunkt__c`?                                  | Trin 3 sender altid `Omlægningsberegner_v5`, også oven på `Diamant: Selvbook`, og Guld-workflowet re-enroller hver gang ([01, spm. 5](01-v4-hubspot-upload.md#åbne-spørgsmål)). Workflow `4677154037` opretter en deal, når feltet er kendt og ikke Selvbook (`docs/hubspotSync/deal-trace.md:294`). Målt: feltet er fri tekst (`string`/`text`, ingen options)                                                                                                                                                                                                                                                                                                | **a** port: overskriv altid. **b** nedgradér aldrig: læs værdien og spring over, hvis den rangerer højere (kræver en rangorden). **c** skriv kun, hvis feltet er tomt                                                                                                                                                                                                                                                                              | nej                                            | a                                                                                                                                                                                                                     |
| 8   | First-touch og utm                                                                 | v4 fjerner 13 nøgler (bl.a. `gclid`, `np_partnership_attr`, `landing_page`) ved update, hvis de har en værdi, men overskriver `utm_*__c` ([01 §3](01-v4-hubspot-upload.md#3-properties-pr-objekt)). Reglen kræver en læsning før PATCH                                                                                                                                                                                                                                                                                                                                                                                                                         | **a** port reglen: læs og fjern. **b** skriv first-touch kun ved create. Ingen læsning, men en kontakt uden attribution får den aldrig. **c** last-touch: overskriv alt                                                                                                                                                                                                                                                                            | nej                                            | A                                                                                                                                                                                                                     |
| 9   | Samtykke sendt på brugerens vegne                                                  | v4 svarer `consented: true` på hvert påkrævet `communicationTypeId`, selvom brugeren kun har sat ét flueben ([01 §3.4](01-v4-hubspot-upload.md#34-meeting-scheduler-book-body)). `ContactInput.Consents` har `granted` pr. samtykke ([03, spm. 7](03-dotnet-integrationspunkter.md#åbne-spørgsmål)). Målt: `hs_legal_basis` er skrivbar og har værdien `Freely given consent from contact`. Subscription-type-id'er er portal-specifikke (hubspot-skill §5)                                                                                                                                                                                                    | **a** port. **b** map fra `ContactInput.Consents`: send kun `true` for givne samtykker, og afvis booking, hvis et påkrævet mangler. **c** konfigurér meeting-linket uden påkrævede samtykkefelter. Samtykketeksten er en juridisk vurdering uden for koden                                                                                                                                                                                         | nej                                            | a. **Ændret 2026-10-26 (PLAT-697):** b. Marketing-samtykke er påkrævet for at booke (René). Med a fik hver booker registreret marketing-samtykke i HubSpot uden at have givet det, fordi prods eneste påkrævede felt er Marketing Information (`380001343`), som reviewet af #549 påpegede. API'et tager bookerens samtykker fra frontenden (`consents` på `POST /meetings/book`) og besvarer hvert påkrævet felt med marketing-beslutningen i stedet for et hårdkodet `true`. Uden aktivt marketing-samtykke afvises bookingen med 400, før HubSpot kaldes. Booking kræver også den telefonverificerede proof, og telefonnummeret tages fra proof'en, så bookingen er bundet til et verificeret nummer (ændrer 6a for booking) |
| 10  | Double-book-guard og forsøgslog (PLAT-543, PLAT-601)                               | v4 har én række pr. HMAC(e-mail, starttid), der overskrives pr. forsøg. "Every attempt is queryable" findes kun i `error_logs` og PostHog ([01 §8](01-v4-hubspot-upload.md#8-møder-og-booking), [01, spm. 13](01-v4-hubspot-upload.md#åbne-spørgsmål)). Tilstand pr. replika er accepteret (én replika længe)                                                                                                                                                                                                                                                                                                                                                  | **a** v4-formen: én række pr. nøgle med lease. **b** én række pr. forsøg (append-only), og guarden læser den seneste. **c** ingen tabel: guarden i hukommelsen og forsøg som struktureret log eller PostHog-event uden identifikatorer. For a og b skal retention vælges (v4: mødestart + 24 t)                                                                                                                                                    | a ja, b ja, c nej                              | Der skal ihvertfald laves en guard mod double booking. Det skal ikke være mulig, men jeg er ikke sikker på dine forslag er de bedste måder at løse det på. Kan du ik' undersøge hvad vi har af andre gode muligheder? **Afgjort 2026-10-14:** ny permanent tabel `meeting_booking` i `Meetings`, én række pr. forsøg, som også er forsøgsloggen (PLAT-601). Tilfælde (i), (ii) og (iii) for trafik gennem os og (iv) fra [05](05-double-booking-guard.md#1-de-fire-tilfælde) blokeres. (ii) er én kommende booking pr. person. Spærrer et kommende `booked` møde, slås det op i HubSpot, og er det aflyst eller slettet, markeres rækken, og den nye booking tillades. `booked`-rækker gemmes til og med mødedagen og purges derefter, alle andre rækker 30 dage. Accepteret risiko: med 6a kan enhver booke på en andens e-mail og spærre ejeren under (ii). **Ændret 2026-10-26 (PLAT-697):** for booking er det nu enhver med en proof. Skitse i §4.3 |
| 11  | Hører møderne til samme isolerede modul?                                           | Møder er ny overflade med kontrakt, Bruno og kontrakttests ([03 §8](03-dotnet-integrationspunkter.md#8-bruno-og-kontrakttests)). Booking skriver `Diamant: Selvbook` på kontakten (PLAT-600). Booking afhænger af meeting-linket og rådgiverens forbundne kalender ([01 §8](01-v4-hubspot-upload.md#8-møder-og-booking)), ikke af contact-strukturen, så den kan overleve oprydningen                                                                                                                                                                                                                                                                          | **a** samme modul: én klient og én nøgle, der slettes samlet. **b** eget `Meetings`-modul, der deler HubSpot-transporten og kalder uploaden for konverteringspunktet                                                                                                                                                                                                                                                                               | nej (se 10)                                    | b. Booking kan godt genbruges senere inde i platformen. Den er ikke unik for onboardingen, så den vil vi gerne beholde efter en oprydning af uploaden                                                                 |
| 12  | Tvivlsomme properties og custom event                                              | Målt: `hs_marketable_status` har `readOnlyValue: true`, og PATCH-referencen siger "Read-only and non-existent properties will result in an error". v4 sender den alligevel. Målt 2026-10-15 i sandboxen: `POST /crm/v3/objects/contacts` gav 201 og `PATCH …/{id}` 200 (batch create og update ens). HubSpot ignorerer egenskaben i stilhed (den forbliver `false`) og gemmer resten, så skrivningen fejler aldrig, og intet lead dead-letters ([01, spm. 8](01-v4-hubspot-upload.md#åbne-spørgsmål)). `hubspot_user_token` er en skrivbar custom property fra 2026-05-07, ikke en standard-property. Eventet `pe310519663_calculator_form_submit` bærer portal-id'et, `/events/2026-03/send` kræver `analytics.behavioral_events.send` og Professional, og `hs_page_url` peger altid på prod-hosten ([01 §3.3](01-v4-hubspot-upload.md#33-custom-event-eventsv3send)) | `hs_marketable_status`: drop eller behold. `hubspot_user_token`: behold (`hutk` findes i `Attribution`) eller drop. Event: port med eventnavnet i konfiguration, eller drop                                                                                                                                                                                                                                                                        | nej                                            | behold dem alle, så må vi se om noget fejler når vi tester uploaden. Jeg har fået af vide at vi ikke skal pille ved logikken og felterne. **Ændret 2026-10-15 i #487-reviewet for tre felter:** `konverteringspunkt__c` og `quiz_navn__c` har nye værdier, og `mobilephone` droppes (se §6, 2026-10-15, sidste afsnit)                                                                              |
| 13  | Hvad indeholder lead'et?                                                           | v4's initial lead har omkring 150 properties: kontakt, attribution, IP og user agent, `posthog_distinct_id`, bolig, resultat, op til 5 lån, husstand og forbrugsgæld ([01 §3.1](01-v4-hubspot-upload.md#31-contact-initial-lead-submitinitiallead--submitinitialleadmulti), [01 §10](01-v4-hubspot-upload.md#10-persondata-der-sendes)). I .NET findes resultatet først som `AcceptedCalculation`/`RefinancingFigures` med PLAT-466 ([03 §7](03-dotnet-integrationspunkter.md#7-calculator-arbejde-der-ikke-er-på-staging-plat-466)). DoD nævner attribution og konverteringspunkt, ikke beregningsfelter                                                      | **a** minimalt lead nu (kontakt, attribution, konverteringspunkt, Ja/Nej) og beregningsfelter efter PLAT-466. **b** fuld v4-payload, bygget efter PLAT-466. **c** kun minimalt lead; beregningsfelter ligger uden for PLAT-596                                                                                                                                                                                                                     | nej                                            | a. Den skal være nem at udvide til at have et fuldt payload                                                                                                                                                           |

Rutinevalg, som jeg har truffet, og som ikke kræver en beslutning:

- **HubSpot-transporten bor i `Infrastructure/HubSpot/`**, som RådtilBolig i `Infrastructure/Raadtilbolig/`. Den skal
overleve uploaden, fordi `Meetings` er permanent (11b). Intet i den kræver ASP.NET Core, som var grunden til
`FinoboPlatform.Email`s eget projekt, og `Infrastructure` har allerede `Microsoft.Extensions.Http.Resilience`.
`FinoboPlatform.HubSpotUpload` refererer `Core` og `Infrastructure` med `MustNotReference`
`FinoboPlatform.Api;Microsoft.AspNetCore` (EF og Npgsql kommer med `Infrastructure`). `Infrastructure` kan ikke
referere uploaden uden en cyklus, så `Meetings` når den kun gennem Core-porten. Et eget `FinoboPlatform.HubSpot`
koster linjer i `slnx`, to Dockerfiles og `LayeringTests` uden en regel mere, og prefixet ville ramme
`FinoboPlatform.HubSpotUpload`, fordi `Directory.Build.targets` matcher med `StartsWith`. Intet her kræver René.
- **Core-porten med null som default.** `IHubSpotUpload` og `NullHubSpotUpload` ligger i `Core/HubSpotUpload/`.
Modulerne registrerer null med `TryAdd`, og `AddHubSpotUpload` erstatter den. Porten tager domæneskrivninger (trin,
kontakt, attribution, udfald), så property-navnene kun findes i uploaden, og fuldt payload er et nyt trin (13a).
- **Håndskrevet HTTP-klient.** HubSpots SDK'er findes kun til Node, PHP, Python og Ruby
([sdks](https://developers.hubspot.com/docs/developer-tooling/sdks/node)), og `HubSpot.NET` er unlisted. Transporten
ejer catch, kun `HubSpotException` forlader HTTP-laget, og retry gælder kun sikre metoder, som hos RådtilBolig.
- **Konfiguration.** En options-sektion `HubSpot` (`PortalId`, `MeetingSlug`, eventnavnet) ligger i `bicep/api.bicep`,
og vault-hemmeligheden er `HubSpot--AccessToken` (ny linje i `VaultSecretNameTests` og `bicep/README.md`).
Namespace-FQDN og kønavn er app settings uden hemmelighed. Uden token får Development og Test en Logging-klient, og
ellers bruges en null-klient, så startup ikke kaster under `dotnet build`. Hemmeligheden er ægte eller fraværende (D111).
- **Lokalt og i previews** bruger `NullHubSpotUpload`, og in-process stand-in'en er fjernet (René 2026-10-15,
se §6). Det ændrer beslutning 4 kun for local og previews: dev skriver stadig til sandboxen. Emulatoren kræver 2 GB og
SQL Server uden Entra ([04 §6.3](04-levering-service-bus.md#63-lokalt-og-i-tests)).
- **Logning.** Logskabeloner må ikke indeholde e-mail, navn, telefon, contact-id, møde-id, mødetid eller
`SessionId`, fordi de når Sentry som uscrubbet breadcrumb-tekst. Der logges kun HTTP-status, HubSpots `category`,
fasen, `MessageId` og `DeliveryCount`.
- **Navne** er engelske: `HubSpotUpload`, `HubSpot:`*, `Meetings` og `meeting_booking`.

## 4. Arbejdsordre

Til Renés go, og ingen implementer starter før det. Én slice-PR pr. række, squash-merget i
`integration/PLAT-596-hubspot-upload`, frigivet til dev med `release-dev.yml` og browser-testet der, og så ét ship-PR
til `staging` som merge commit. PLAT-596's børn er Tasks, så "ny" betyder en Task, der ikke er oprettet endnu.

### 4.1 Trigger-momenterne i det nye flow

Beslutning 3 kræver v4's kald på v4's tidspunkter. Tre af de fem øjeblikke har intet API-kald i dag, eller kaldet
mangler e-mailen, og de kræver en kontraktændring. Det støder mod DoD'ens "generated client unchanged when stubs are
replaced", så slice 3 lægger alle ændringer fast, før logikken bygges. Mødetiderne (`GET /meetings/slots`, navn
foreslået) er også nye. Search, first-touch og 400-retry ligger i handleren bag køen, ikke i kaldestederne.

| v4-moment | v4-kald | I dag | Endpoint i nyt flow | Kontraktændring |
| --- | --- | --- | --- | --- |
| Initial lead, trin 3a før OTP | `submitInitialLead` | intet kald: kontakttrinnet gemmer kun i store og går til 3b (`apps/web/src/features/onboarding/hooks/use-contact-step-form.ts:47-57`). `POST /otp/send` bærer kun telefonen | nyt offentligt `POST /onboarding/lead` med rate limit 5/min/IP og indtil videre uden Turnstile (N1 a, bekræftet af René 2026-10-14) | **ja** |
| Telefon efter OTP | `updatePhoneInHubSpot` | `POST /otp/verify` bærer `lead.contact` og `attribution` (`use-otp-step.ts:51-57`), og telefonen er verificeret i challengen | `POST /otp/verify` | nej. `np_partnership_attr` (PLAT-599) udvider `attributionSchema`: **ja** |
| `Diamant: Selvbook` efter booking | CRM-sync i `bookSelvbookMeeting` | ingen møde-endpoints ([03 §2](03-dotnet-integrationspunkter.md#2-hvor-lead-data-opstår-i-dag)) | nyt `POST /meetings/book` (navn foreslået) | **ja**, nyt endpoint |
| Diamant og Ja, trin 4 | `updateLeadWithDiamond` | `POST /onboarding/economic-check`, men body'en har ingen e-mail, og proof'en har kun telefonen (`OnboardingEndpoints.cs`) | `POST /onboarding/economic-check` | **ja**: `email` i body |
| Nej, trin 4 | `updateLeadWithNej` | intet kald: webben navigerer direkte (`EconomicCheckStep.tsx:62-65`), og API'et afviser `false` (`AcceptEconomicCheckRequest.cs:18`, `[AllowedValues(true)]`) | samme endpoint med `acceptedEconomicCheck: false` (§6, spm. 2) | **ja** |

### 4.2 Slices

René godkendte arbejdsordren 2026-10-14.

| # | Jira | Indhold | Afhænger af | Kontrakt, `openapi.json`, Bruno |
| --- | --- | --- | --- | --- |
| 0 | PLAT-602 | Sandbox klar (§5): meeting link og API'ets egen nøgle hos René. Portal-id'et i hubspot-skillen og `.env.mcp.example` rettes på en egen skill-branch mod `staging` | intet | nej |
| 1 | PLAT-605 | Permanent HubSpot-transport i `Infrastructure/HubSpot/` (§3, rutinevalg): typed `HttpClient`, `HubSpotOptions`, `HubSpotException`, resilience, portalvagt, null- og Logging-klient. `HubSpot--AccessToken` i `VaultSecretNameTests` og `bicep/README.md`, `HubSpot__PortalId` og `HubSpot__MeetingSlug` i `bicep/api.bicep` | intet | nej |
| 2 | PLAT-608 (under PLAT-540) | Service Bus-IaC pr. miljø: namespace (Standard, `disableLocalAuth`) og kø (`requiresSession`, `requiresDuplicateDetection`, `maxDeliveryCount: 6`, ikke partitioneret) i `main.bicep`, Data Sender og Data Receiver til API'ets identitet i `environment-role-assignments.bicep`, app settings i `api.bicep` og en metric-alarm på `DeadletteredMessages`, repoets første alarm ([04 §6](04-levering-service-bus.md#6-miljøer-og-iac)). René kører `platform.bicep` og `deploy-infrastructure.yml` | intet | nej |
| 3 | PLAT-606 | Kontrakter først: alle ændringer fra §4.1 plus mødetiderne, med stub-svar og alle bookingens svarkoder (booket, allerede booket, i gang, tiden er taget, ikke bekræftet). Herefter ændrer ingen slice `openapi.json` | N1 a (bekræftet 2026-10-14), kun for 3a-kaldet | **ja**, alle tre |
| 4 | PLAT-540 (feature-branch), delt i PLAT-609, PLAT-619, PLAT-622 og PLAT-618 (§4.2.1) | Uploaden i små PRs: Core-porten og `POST /onboarding/lead` (PLAT-609), `FinoboPlatform.HubSpotUpload` med Service Bus-senderen (PLAT-619), attribution, visit og cookie-samtykke-gaten (PLAT-622), og processoren, settlement og handleren (PLAT-618). #482 blev lukket 2026-10-15 som for stor (ca. 4.250 linjer) | 1, og 2 før deploy til dev | nej |
| 5 | PLAT-610 (under PLAT-540; S1 merget #535, S2 PLAT-644 #536 merget 2026-10-20), PLAT-599 | `POST /onboarding/lead` er nu første kaldested og bygges i PLAT-609. PLAT-610 dækker kun de resterende trigger-punkter: verificeret telefon og economic-check, se arbejdsordren i §4.4. Selvbooking er PLAT-600 (8), og `np_partnership_attr` sendes allerede med lead'et | 3, 4 | se §4.4.3 |
| 6 | PLAT-542, PLAT-544 | `Meetings`-modulet: GET-tider direkte fra availability-siden (#488, ca. 616 linjer, erstatter det lukkede #481). #488 (PLAT-542) er merget. Booking-info-læsningen og setup flyttet til PLAT-543, hvor de bygges sammen med kalderen. PLAT-544 er #513 (draft, ind i integrationsbranchen): en fast `HubSpotSchedulerClient.AvailabilityTimeout` på 8 s pr. kald (K1 omdøber den til `ReadTimeout` og sætter 3 s, A10), og en misdannet availability-side (null, tid uden for intervallet, slut ≤ start) giver 502 `bad_gateway`. Et slot med længde nul tæller også som misdannet | 1, 3 | nej |
| 7a | PLAT-543, PLAT-544 | Booking-endpointet (v4 #7) med svarkoderne fra 3, over transporten | 3, 6 | nej |
| 7b | PLAT-601 | `meeting_booking` (§4.3) med migration, deny note og re-scaffold, guard, aflysningstjek, recovery (v4 #8-#10), forsøgslog, retention og `Meetings--EmailKeySecret` | 7a og Renés review af §4.3 | nej |
| 8 | PLAT-600 | `Diamant: Selvbook` gennem Core-porten efter et booket møde. Trin 4 ligger før booking-kortet, og sessionen holder rækkefølgen, så v4's `keepSelvbookKonverteringspunkt` er unødvendigt. En fejl rammer aldrig booking-svaret | 4, 7a | nej |
| 4a | PLAT-617 | API'et kører på én replika: `maxReplicas` 1 i alle miljøer i `bicep/api.bicep`, skalér CPU og hukommelse op i stedet, og lav pool-regnestykket i `docs/api/reference/data-layer.md` om (§6, 2026-10-15, spm. 3). PR #510 (draft, ind i `staging`): `maxReplicas` 1 i alle miljøer gennem det fælles container-app-modul, `minReplicas` uændret (dev og previews 0, staging og prod 1). Den eksplicitte HTTP-skaleregel er fjernet, og Container Apps' standardregel vækker dev og previews fra nul. Størrelsen går fra 0,5 vCPU / 1 GiB til 1 vCPU / 2 GiB (×2), og Renés beslutning er stadig åben (§6, 2026-10-16). Pool `MaximumPoolSize` går fra 3 til 4. Container Apps skalerer ikke vertikalt af sig selv: en større størrelse er en skabelonændring og en ny revision | intet. **Skal lande før 5 og 8** | nej |
| 9 | PLAT-607 (arbejdsordre i §4.5) | Resten af v4's lead undtagen `auto_ai_svar__c`: bolig, resultat, lån, tre realkreditlån og Raadtilbolig-fakta, i fem sub-tasks (S0-S3, S6) plus en frontend-sub-task. Husstand, bank, formål og forbrugsgæld er flyttet til PLAT-651 (René 2026-10-20). Uploades, når beregningen kører i `POST /calculators/refinancing/public` (§6, besluttet 2026-10-20). Alt undtagen husstand og forbrugsgæld skal med før prod | 5 (#536) for S1, S0 intet. F1-F5 er besluttet (§6) | **ja**: `email`, `consents` og `property` på beregningen (F1 a, F2 a, S1) og højst 3 `realkredit`- og 2 `banklaan`-lån (F4 d, S0). **Status 2026-10-21:** S0 (#540), S1 (#539), S2 (#544), S3 (#542) og S6 (#545) er merget. Ship-PR'et er #549 (draft). PLAT-646 skal flyttes til Done i hånden, og PLAT-607 er In Progress, til René har besluttet, om den lukkes (kun PLAT-650, frontend, er tilbage) |

### 4.2.1 Omstruktureringen 2026-10-15: små PRs

#482 (PLAT-609, ca. 4.250 linjer) og #481 (PLAT-542, ca. 1.950 linjer) blev lukket som for store. Task PLAT-540 har nu
feature-branchen `feat/PLAT-540-hubspot-initial-lead`, skåret fra integrationsbranchen, og kædede sub-tasks:

| Jira | PR | Indhold | Base |
| --- | --- | --- | --- |
| PLAT-609 | #486 | Core-porten `IHubSpotUpload` med kun `SubmitLeadAsync`, `NullHubSpotUpload` og `POST /onboarding/lead`, der kalder den. Merget ind i PLAT-540-branchen 2026-10-16 | PLAT-540-branchen |
| PLAT-619 | #487 | `FinoboPlatform.HubSpotUpload` med Service Bus-senderen. Mapper kun contact og conversion og kaster aldrig (en warning plus `IIssueReporter`). Registreres via den `bool`, `AddPlatformHubSpot` nu returnerer. `SendTimeout` er fast 5 s og ikke konfigurerbar, og namespace valideres ved startup. Merget ind i PLAT-540-branchen 2026-10-16 | #486 |
| PLAT-622 | #512 (draft) | Attribution, visit og cookie-samtykke-gaten i `LeadWrite`. Rengøreren dækker alle 11 tracking-id'er, og `sanitizeString` er porteret. `client_user_agent` gates på marketing-samtykke og `posthog_distinct_id` på statistics-samtykke, begge som i v4 | PLAT-540-branchen |
| PLAT-618 (S1) | i gang, branch `feat/PLAT-618-upload-processor` kædet på #512 | Processoren, settlement og handleren: søg på e-mail, derefter create eller update. Én udfaldstype med en indlejret enum, intet leveringslag. Ca. 650 linjer inkl. tests og docs | #512 |
| S2 = PLAT-628 | efter S1 | "Back off a failed HubSpot write under the session lock and dead-letter it after six deliveries": `Transient`/`Rejected`, backoff under session-lock, dead-letter efter seks leveringer og en Sentry-issue. Ca. 430 linjer. **Skal merges før enhver release** (søgelag giver 409 og brænder seks leveringer på få sekunder) | S1 |
| S3 = PLAT-629 | efter S1, parallelt med S2 og S4 | "Pace the upload's HubSpot calls to 4 searches and 15 calls a second": `HubSpotCallBudget`. Ca. 130 linjer | S1 |
| S4 = PLAT-630 | efter S1, parallelt med S2 og S3 | "Keep a contact's first-touch attribution when a later lead updates it": de 13 first-touch-navne defineres ét sted, og update beholder dem, kontakten allerede har. Ca. 115 linjer | S1 |

- PLAT-618 er en Subtask under PLAT-540 og kan ikke have børn, så S2-S4 er nye søskende-sub-tasks under PLAT-540. PLAT-618 er S1. S2-S4 er oprettet 2026-10-19 som PLAT-628, PLAT-629 og PLAT-630, hver blokeret af PLAT-618. Opdelingen er foreslået i `plat618-plan/split.md`.
- #506 er draft-PR'et, der samler PLAT-540-branchen ind i integrationsbranchen.
- Flyttet ud til senere: PLAT-620 (calculator-eventet) og PLAT-621 (dead-letter-purge). PLAT-621 er merget (#533).
- Droppet, til en afvisning ses: retry af afvist property.
- PLAT-540-branchen frigives kun til dev som helhed. PLAT-619 alene fylder køen uden nogen læser.
- Nye opgaver: PLAT-623 (fjern HubSpot-transportens dobbeltregistrerings-scan, efter #487 og #488; merget, #531), PLAT-634 (merget, #532), og en klient-IP-note på PLAT-612 (`IPAddress.TryParse` i `ClientIpResolver`).
- Ved siden af: #483 (draft til `staging`, `hs_marketable_status` ignoreres af HubSpot, ført i skillen og `docs/hubspotSync`) og #484 (draft til `staging`, agent-retningslinjerne for de nye arbejdsregler, se handoff §1/§7).

**Rækkefølge.** PLAT-617 (4a) er en forudsætning for 5 og 8, de to slices der begynder at sende rigtige skrivninger: `HubSpotCallBudget` er tilstand pr. replika. 1, 2 og 3 kører parallelt fra start, og 0 kører hos René ved siden af. Derefter kører 4 (efter 1)
og 6 (efter 1 og 3) parallelt, så 5 (efter 3 og 4) og 7a (efter 6) parallelt, så 7b (efter 7a) og til sidst 8 (efter 7a). 5 og 8 starter først, når 4a er landet. Live-test mod
sandboxen kræver 0. Ship-PR'et kræver 0-8.

**Konflikter.** 3 og 5 rører `AcceptEconomicCheckRequest.cs` og `OnboardingService.AcceptEconomicCheck`, som
PLAT-466 også ændrer ([03 §7](03-dotnet-integrationspunkter.md#7-calculator-arbejde-der-ikke-er-på-staging-plat-466)).
Konflikten er lille, to felter og ét kaldested, og opstår, når PLAT-466 når `staging` og merges ind. 5 rører
desuden `OtpService`, som PLAT-541 hærder.

**Tilstødende.** PLAT-554 (PostHog) kommer efter 5, 7a og 7b, fordi kaldestederne ligger i Otp og Meetings. Nye eventnavne
pinnes i `CrossLanguageContractTests`, og booking har ingen proof og dermed intet verificeret nummer som distinct id
([05 §3](05-double-booking-guard.md#3-forsøgsloggen-plat-601)). PLAT-546 er frontend-udviklerens (§6, spm. 6) og kan
starte mod stubbene, når 3 er merget. Den tilføjer de to kald, webben ikke laver i dag: 3a (N1 a) og Nej på trin 4.

### 4.3 `meeting_booking`, skitse

> René har godkendt tabellen, og om kolonnedesignet siger han: "Det er en fin start".

Én række pr. forsøg i `platform.meeting_booking`, ejet af `Meetings`. Rækkerne er både guarden og forsøgsloggen
(PLAT-601), i formen 05 nr. 12a ([05 §2](05-double-booking-guard.md#2-mulighederne)).

| Kolonne | Type | Indhold |
| --- | --- | --- |
| `id` | `uuid` pk | `gen_random_uuid()` |
| `email_key` | `text not null` | HMAC-SHA256 af den trimmede, lowercasede e-mail i hex, med vault-hemmeligheden `Meetings--EmailKeySecret` (navn foreslået, ny linje i `VaultSecretNameTests` og `bicep/README.md`), adskilt fra `OnboardingProof--Secret` som i v4. Uden den afvises booking (fail-closed, D111) |
| `meeting_slug`, `starts_at` | `text`, `timestamptz`, not null | linket (`HubSpot:MeetingSlug`) og den valgte tid |
| `status` | `text not null` | se nedenfor, lukket af ét check constraint (D160) |
| `lease_expires_at` | `timestamptz null` | nu + 60 s som v4, netop ved `pending` (check constraint) |
| `http_status`, `hubspot_category` | `smallint null`, `text null` | forsøgsloggens udfald, uden PII |
| `created_at`, `resolved_at`, `expires_at` | `timestamptz` | start, udfald og retention (nedenfor) |

**Status.** Åbne: `pending` (lease løber), `unknown` (timeout eller 5xx, recovery fandt intet) og `booked`.
Lukkede: `rejected` (HubSpot 4xx), `failed` (afklaret uden møde), `blocked` (guarden afviste), `cancelled` (aflyst
eller slettet i HubSpot) og `elapsed` (booket møde, hvis start er passeret). **`cancelled` og `elapsed` udgik 2026-10-27**
(§6).

**Partielle unikke indekser**, begge `where status in ('pending', 'unknown', 'booked')`. `unique (email_key)` giver
én åben booking pr. person på tværs af links og lukker (i), (ii) og (iv). En udløbet `pending` er et nedbrud mellem
HubSpot og vores skrivning og behandles som `unknown`. `unique (meeting_slug, starts_at)` lukker (iii) for trafik
gennem os, men kun på et personligt link, så det udgår ved round robin (§5). Dertil `(email_key, created_at)` til
loggen og `(expires_at)` til sweepet. `now()` kan ikke stå i et indeks, så et passeret `booked` bliver `elapsed`,
når en konflikt rammer det. **Erstattet 2026-10-27:** se §4.7.2 og §6.

**Indekset på `email_key`.** D6 (PLAT-682, 2026-10-26) fjernede `(email_key, created_at)`, da ingen kode læste det.
René tilføjede 2026-10-30 et almindeligt indeks på `email_key`, fordi overlap-tjekket nu læser efter det (§6).

**Forløbet** holder ingen transaktion hen over HubSpot, fordi poolen har 3 forbindelser pr. replika
([data-layer](../../docs/api/reference/data-layer.md#where-the-pool-ceiling-of-3-comes-from)):

1. Kort transaktion: sweep og `insert … on conflict do nothing` som `pending`. Ved konflikt (også `23505`) giver en
   gyldig lease "i gang", `booked` på samme tid den eksisterende booking, og et passeret `booked` bliver `elapsed` med
   et nyt forsøg. Et kommende `booked` på en anden tid eller et `unknown` udløser aflysningstjekket, og konflikt på
   tiden alene giver "tiden er taget". Hvert afvist forsøg får en `blocked`-række. **Erstattet 2026-10-27:** se §4.7.2
   og §6.
2. `POST …/meetings/meeting-links/book` uden transaktion, 15 s som v4.
3. Kort transaktion: 200 giver `booked`, 4xx `rejected`, timeout eller 5xx recovery (3 s) og så `booked` eller `unknown`.
   **Recovery udgik med K4 2026-10-27** (§6).

**Aflysningstjekket** (**droppet 2026-10-27** med K4, PLAT-684) sker ved booking og er ingen sync. Book-svaret har intet CRM-møde-id, kun `calendarEventId` og
`contactId` ([create-meeting](https://developers.hubspot.com/docs/api-reference/2026-03/scheduler/meetings/create-meeting)),
så tjekket bruger requestens e-mail og rækkens `starts_at` og gemmer intet HubSpot-id. Det er v4's recovery-kæde:
`GET /crm/objects/2026-03/contacts/{email}?idProperty=email`, kontaktens associations til meetings (v4 #9) og
`POST /crm/objects/2026-03/meetings/batch/read` med `hs_meeting_start_time` og `hs_meeting_outcome`, matchet ±60 s.
Signalet er `hs_meeting_outcome`: "scheduled, completed, rescheduled, no show, and canceled"
([meetings guide](https://developers.hubspot.com/docs/api-reference/2026-03/crm/activities/meetings/guide)), og
eksemplet bruger `SCHEDULED`, så aflyst er formentlig `CANCELED` (casing **uverificeret**). At et slettet møde
forsvinder fra associations, er **uverificeret**, så "ikke fundet" tæller kun som slettet, når rækken er ældre end fx
10 min, og ellers `blocked`. Meetings `GET` og batch read kræver `crm.objects.contacts.read` (Required Scopes, læst
2026-10-14). Association-læsningen er **uverificeret** (§5).

**Retention.** `expires_at = greatest(created_at + 30 dage, starts_at)`: `booked`-rækker gemmes til og med dagen, mødet finder sted, og purges derefter; alle andre rækker gemmes 30 dage
(**Afgjort 2026-10-14**). En booket række bevares dermed ud over 30 dage, ellers åbner (ii) igen for møder langt ude (v4's kalender viser 12 måneder). **Purge:**
sweepet i trin 1, som `AuthFlowRetention.DeleteExpiredAsync`, i `Infrastructure/Persistence/Meetings/`, permanent.
Bookes der intet, ligger udløbne rækker til næste booking. En hård grænse kræver et dagligt Container Apps Job
(præcedens `bicep/migrate.bicep`).

**RLS og grants** som `platform.auth_flow`: ingen grant eller policy for `authenticated`, og runneren sætter forced
RLS og backend-politikken på. Deny note i `PolicylessTables` som den femte og samme begrundelse i table comment.
Adgang via `RunAsBackendAsync` (`service_role`), fordi booking sker uden session og kan ske før `create-account`
(begge kort ligger på resultatsiden, `ResultScreen.tsx:68-69`), så der er ingen fremmednøgle til `platform.person`.

**Accepteret risiko:** med beslutning 6a kan enhver, der kender en e-mail, booke først og spærre ejeren under (ii). **Ændret 2026-10-26 (PLAT-697):** booking kræver nu proof'en, så det er enhver med en proof, der kender en e-mail.

### 4.4 PLAT-610 arbejdsordre (2026-10-19)

Til Renés go, og ingen implementer starter før det. Initial lead er bygget og kører på dev (PLAT-609, PLAT-622 og
PLAT-633), og PLAT-617 (4a) er landet med #510. PLAT-610 dækker de to resterende trigger-punkter fra §4.1: telefonen
efter OTP og Ja eller Nej på trin 4. Selvbooking er PLAT-600 (slice 8), blokeret af PLAT-543. v4-henvisningerne er fra
[01 §2](01-v4-hubspot-upload.md#2-trigger-kort) og [01 §3.2](01-v4-hubspot-upload.md#32-contact-senere-opdateringer-delvise-payloads),
og .NET-stierne på integrationsbranchen udelader `apps/api/src/FinoboPlatform.`.

#### 4.4.1 Trigger-punkterne

| Trigger | v4 sendte | .NET sender (beslutning 3 og #487-reviewet) | Data i .NET i dag | E-mailen, som processoren søger på |
| --- | --- | --- | --- | --- |
| Telefon efter OTP | `updatePhoneInHubSpot` (`leads/updatePhoneInHubSpot.ts:34-45`, kaldt fra `contact/Step3cOtp.tsx:108-121`): `phone` og `mobilephone` = `"+45 XX XX XX XX"`, `konverteringspunkt__c = "Omlægningsberegner_v5"` | `phone = "+45 12 34 56 78"` og `konverteringspunkt__c = "Platform_Onboarding"`. Aldrig `mobilephone` | `POST /otp/verify`. Det verificerede nummer er challengens `Phone` i `OtpService.Verify` (`Core/Modules/Otp/OtpService.cs:57-80`). `lead` valideres, men `VerifyOtpLead.ToInitialLead()` reducerer den til ét flag til PostHog (`Api/Modules/Otp/Requests/VerifyOtpLead.cs:20`), og resten kasseres | `lead.contact.email` på verify. `lead` er valgfri (`VerifyOtpRequest.cs:19-21`), og uden den er der ingen e-mail og dermed ingen skrivning |
| Ja, trin 4 | `updateLeadWithDiamond` (`leads/updateLeadOutcome.ts:54-64`, kaldt fra `leadBooking/useEconomicResultFlow.ts:150-162`): `leadtype__c = "Diamant"`, `resultat__ja_nej_til_okonomitjek_2 = "Ja"`, `konverteringspunkt__c = "Diamant: Omlægningsberegner_v5"`, `auto_ai_svar__c` = AI-teksten | `leadtype__c = "Diamant"`, `resultat__ja_nej_til_okonomitjek_2 = "Ja"` og `konverteringspunkt__c` efter §6, P2. `auto_ai_svar__c` efter §6, P3 | `POST /onboarding/economic-check` bærer `acceptedEconomicCheck`, `email` og `result` (`Api/Modules/Onboarding/Requests/AcceptEconomicCheckRequest.cs`). Endpointet giver kun proof'ens telefon og svaret videre (`OnboardingEndpoints.cs:141-153`), så `email` og `result` kasseres | `email` i body'en, påkrævet siden PLAT-606 (`AcceptEconomicCheckRequest.cs:18-25`) |
| Nej, trin 4 | `updateLeadWithNej` (`leads/updateLeadOutcome.ts:140-151`, kaldt fra `useEconomicResultFlow.ts:163-172`): `konverteringspunkt__c = "Omlægningsberegner_v5"`, `resultat__ja_nej_til_okonomitjek_2 = "Nej"`, `auto_ai_svar__c`, hvis den ikke er tom. `leadtype__c` udelades, så workflowet kan sætte Guld | `konverteringspunkt__c = "Platform_Onboarding"` og `resultat__ja_nej_til_okonomitjek_2 = "Nej"`. Ingen `leadtype__c` | samme endpoint med `acceptedEconomicCheck: false`, som API'et har taget imod siden PLAT-606 | samme |

- **Målt i sandboxen 2026-10-19** med `hubspot-get-property`: `leadtype__c` og `resultat__ja_nej_til_okonomitjek_2` er
  `string`/`text` uden options og med `readOnlyValue: false`, så `Diamant`, `Ja` og `Nej` skrives som tekst.
- **Kun egne nøgler**, som i v4: ingen `firstname`, `quiz_navn__c`, `hs_legal_basis`, `hs_marketable_status` eller
  marketingdato. Handleren (search, create eller update, first-touch, backoff og kaldebudget) ændres ikke.
- **Finder search intet**, opretter en senere skrivning kontakten med kun sine egne nøgler og `lifecyclestage =
  subscriber`, også som i v4 ([01, spm. 6](01-v4-hubspot-upload.md#åbne-spørgsmål)). Derfor kræver begge trigger-punkter
  en samtykke-gate (4.4.2).
- **E-mailen alene autoriserer** (beslutning 6a): en `lead` på verify med en andens e-mail skriver det verificerede
  nummer på den andens kontakt.
- **Webben kalder ingen af dem i dag.** `apps/web/src/features/onboarding` har kun adressetrinnet. PLAT-546 skal sende
  `lead` på verify, ellers når telefonen aldrig HubSpot.
- **PLAT-466 er merget** (#468) og synket ind, så konflikten om `AcceptEconomicCheckRequest` i §4.2 er væk.

Rutinevalg, som jeg har truffet, og som René kan vende:

- **Kaldet ligger i endpointet**, som `SubmitLeadAsync` (`OnboardingEndpoints.cs:51-75`), og ikke i servicen, som §3
  skrev. `OtpService.Verify` forbliver synkron og uden ny afhængighed, og `OtpVerified` får det verificerede nummer med.
  Samtykkereglen læser request-DTO'en, der ligger i `Api`.
- **Telefonen er challengens verificerede nummer**, ikke `lead.contact.phone`, der er valgfri og ikke verificeret.
- **Samtykkereglen** `HasMarketingConsent` (`OnboardingEndpoints.cs:77-83`) flyttes ét sted hen, som begge endpoints
  kalder.
- **Ingen `ContactWriteKind`** som i `fb118f41`: handleren behandler alle skrivninger ens, så intet ville læse den.
  Gælder ikke, hvis René vælger P1 a.
- **`OtpModuleStartup` registrerer også `NullHubSpotUpload`** med `TryAdd`, fordi verify nu tager porten. `Program.cs`
  kalder `AddHubSpotUpload` før `AddOtpModule` (linje 46 og 52), så den rigtige upload lander stadig.
- **Nej får `Platform_Onboarding`**: Renés omdøbning fra #487 gælder direkte for v4's basisværdi.

#### 4.4.2 Samtykke ved de senere trigger-punkter

PLAT-633 gater kun `POST /onboarding/lead` (`OnboardingEndpoints.cs:63-72`). Handleren opretter ved et miss
(`HubSpotUpload/HubSpot/ContactWriteHandler.cs:34`), så uden en gate ville en telefon- eller Ja/Nej-skrivning for en
person, der afslog `marketing_information`, oprette kontakten alligevel. Det bærer requestene i dag:

| Kilde | Samtykke | Evidens |
| --- | --- | --- |
| `POST /otp/verify` | ja, når `lead` er med: `lead.contact.consents`, 1-10 beslutninger i samme `ContactInput` som `/onboarding/lead` | `VerifyOtpRequest.cs:19-21`, `ContactInput.cs:54-59` |
| `POST /onboarding/economic-check` | nej, kun `acceptedEconomicCheck`, `email` og `result` | `AcceptEconomicCheckRequest.cs` |
| person-rækken | findes ikke endnu. `create-account` opretter den og gemmer samtykkerne, men ligger efter trin 4 på resultatsiden | §4.3, §6 svar 2 fra 2026-10-14 |

| | Mulighed | Evidens og konsekvens | Størrelse |
| --- | --- | --- | --- |
| a | De senere skrivninger opdaterer kun og opretter aldrig: `ContactWrite` får et flag, og handleren springer create over | Ingen kontraktændring. Men search halter fra 30 s til minutter ([01, spm. 7](01-v4-hubspot-upload.md#åbne-spørgsmål)), og telefonen kommer sekunder efter lead'et, så et miss kan ikke skelnes fra et afslag. Som transient brænder en afvisers telefon seks leveringer over ca. 31 min og ender som dead-letter, Sentry-issue og alarm pr. person. Droppet i stedet mister den en samtykkende persons telefon. En afviser, der allerede er kontakt, fx fra v4, opdateres stadig. Afviger fra v4, hvor en delvis skrivning opretter | ca. 200-300 linjer i handleren, beskedformatet og testene, i S1 |
| b | Hver request gates på sine egne samtykker med reglen fra `/onboarding/lead`: verify på `lead.contact.consents`, economic-check på et nyt `consents` | Samme regel og samme tillid som `/onboarding/lead`, nemlig browserens egne flueben. Uafhængig af søgelag og af `create-account`. Telefonen kræver ingen kontraktændring. Economic-check gør, og det bryder slice 3's frys for netop dette felt (4.4.3). Ingen klient kalder endpointet endnu. Samme form passer på PLAT-600's booking-request senere | ca. 60-100 linjer ekstra i S2, med `openapi.json`, `generated/` og Bruno |
| c | Samtykket læses fra person-rækken på e-mail eller telefon | Rækken findes ikke ved verify eller economic-check. Et lager nøglet på e-mail før `create-account` er en ny tabel, der kræver Renés godkendelse | ikke mulig uden ny tabel |
| d | Verify lægger marketing-samtykket i den signerede proof, og economic-check læser det | Ingen ændring i `openapi.json`, og klienten kan ikke ændre samtykket efter verify. Men proof-formatet deles med webben (`phoneVerifiedPayloadSchema` og `onboarding-proof.vectors.json` i `packages/api-contracts/shared`, `apps/web/src/lib/auth/onboarding-proof.ts`), 8 testfiler bygger `PhoneVerifiedProof`, og det er auth-kode. Når kun endpoints bag proof'en, ikke booking (PLAT-600 har ingen proof, §4.3). Verify uden `lead` giver intet samtykke og dermed ingen Ja/Nej | ca. 250-350 linjer i C# og TypeScript, som en egen slice før S1 |

Anbefalingen var **b**: samme regel og tillid som det, der allerede kører, ingen afhængighed af søgelag, og kun én
kontraktændring. René valgte b (§6, P1).

#### 4.4.3 Kontraktpåvirkning

- **Telefonen: ingen** i `openapi.json` eller `packages/api-contracts`. E-mailen og samtykkerne ligger allerede i
  `VerifyOtpLead`, og `VerifyOtpResponse.From` mapper kun token og udløb, så nummeret i `OtpVerified` når ikke svaret.
  Bruno-eksemplet `Otp/Verify OTP.bru` sender i dag kun `code` og får en `lead` med marketing-samtykke.
  `docs/api/modules/otp.md:93-96`, der siger, at resten af lead'et kasseres, rettes.
- **Ja/Nej afhænger af P1.** Med a eller c ingen. Med b får `AcceptEconomicCheckRequest` feltet `consents` med samme
  skema som `ContactInput.consents`. Det ændrer `apps/api/openapi.json`, `packages/api-contracts/generated/contracts.ts`
  og `contracts.zod.ts` (`pnpm --filter @finobo/api-contracts generate`), `Onboarding/Accept economic check.bru` og
  `docs/api/modules/onboarding.md:118-122`, der siger, at `email` kasseres. Et påkrævet felt er et
  `required-request-field-added`, som CI's breaking-change-gate kun lader passere med labelen
  `contract-breaking-change`. Et valgfrit felt, hvor fravær tæller som afslag, er ikke et brud. Med d ingen ændring i
  `openapi.json`, men i `phoneVerifiedPayloadSchema`, testvektorerne og webbens proof-læsning.

#### 4.4.4 Slices

To nye sub-tasks under PLAT-540, hver med sin PR ind i `integration/PLAT-596-hubspot-upload`. Kildestierne udelader
`apps/api/src/FinoboPlatform.`, og `tests/` og `bruno/` ligger under `apps/api/`. Linjetallene er med tests og docs og
gælder P1 b.

| # | Jira-titel | Indhold | Filer | Ca. linjer | Verificerbart |
| --- | --- | --- | --- | --- | --- |
| S1 (PLAT-610, merget, #535) | "Queue the verified phone for HubSpot after OTP verify" | Porten får `RecordVerifiedPhoneAsync(email, phone)`, og `NullHubSpotUpload` og `RecordingHubSpotUpload` følger med. `OtpVerified` får det verificerede nummer. `OtpEndpoints.Verify` bliver async og køer skrivningen, når `lead` er med, og marketing-samtykket er givet, efter den flyttede samtykkeregel. I uploaden: skrivningen (`phone`, `konverteringspunkt__c`), telefonformatet delt med `LeadWrite` (`SpacedPhone`, linje 56), og `ServiceBusHubSpotUpload` sender alle skrivninger ad samme vej | `Core/HubSpotUpload/` (port, null), `Core/Modules/Otp/OtpVerified.cs`, `OtpService.cs` (én linje), `Api/Modules/Otp/OtpEndpoints.cs`, `OtpModuleStartup.cs`, `Api/Modules/Onboarding/OnboardingEndpoints.cs`, `HubSpotUpload/Writes/`, `HubSpotUpload/ServiceBus/ServiceBusHubSpotUpload.cs`, tests (`OtpEndpointTests`, `OtpApiHost`, `RecordingHubSpotUpload`, en unit-test af skrivningen, `ServiceBusHubSpotUploadTests`), `bruno/Otp/Verify OTP.bru`, `docs/api/shared/hubspot-upload.md`, `docs/api/modules/otp.md` | 300-350. Med P1 a 550-650 (handleren hører til her). Med d går proof-ændringen forud som egen slice | Unit: skrivningen for `+4512345678` er præcis `phone = "+45 12 34 56 78"` og `konverteringspunkt__c = "Platform_Onboarding"`, uden `mobilephone`, og e-mailen er trimmet og lowercased. Kontrakttest: rigtig kode og `lead` med givet marketing-samtykke giver én skrivning med challengens nummer. Afslået samtykke, ingen `lead` eller forkert kode giver ingen. `git diff` på `openapi.json` er tom. `dotnet build`, `dotnet test` og `dotnet format --verify-no-changes` er grønne. Live efter release-dev: Bruno-turen lead, send og verify giver en sandbox-kontakt med `phone` |
| S2 (PLAT-644, #536 åben) | "Queue the economic-check answer for HubSpot" | `EconomicCheckAnswer` (e-mail og svar) og `RecordEconomicCheckAsync` på porten. `AcceptEconomicCheck` bliver async og køer svaret efter P1. Ja giver `leadtype__c`, `resultat__ja_nej_til_okonomitjek_2 = "Ja"` og P2's `konverteringspunkt__c`. Nej giver `"Nej"` og `Platform_Onboarding`. PostHog-eventet er uændret, kun ved Ja. Med P1 b: `consents` på requesten | `Core/HubSpotUpload/` (port, null, `EconomicCheckAnswer.cs`), `Api/Modules/Onboarding/OnboardingEndpoints.cs`, `AcceptEconomicCheckRequest.cs`, `HubSpotUpload/Writes/`, tests (`OnboardingEndpointTests`, unit-test af skrivningen, `RecordingHubSpotUpload`), `bruno/Onboarding/Accept economic check.bru`, `docs/api/modules/onboarding.md`, `docs/api/shared/hubspot-upload.md`. Med b også `openapi.json` og `packages/api-contracts/generated/` | 300-350. Med P1 a 250-300 | Unit: Ja og Nej giver præcis nøglerne ovenfor, og Nej har ingen `leadtype__c`. Kontrakttest: givet samtykke giver én skrivning med requestens e-mail og svar, afslået giver ingen, og svaret er 204 i alle tilfælde. Med b viser `openapi.json`-diff'en kun `consents`, `generate` giver intet drift, og `contracts-check` er grøn (med labelen, hvis feltet er påkrævet). DoD (P4): lead, verify og economic-check Ja på dev giver én sandbox-kontakt med navn, `phone`, `leadtype__c = Diamant`, `resultat__ja_nej_til_okonomitjek_2 = Ja` og P2's `konverteringspunkt__c` |

**Rækkefølge.** S1 (PLAT-610) bygges nu på `feat/PLAT-610-verified-phone-to-hubspot`. S2 (PLAT-644) kædes på S1 (base er S1-branchen, indtil S1 er merget), fordi
begge tilføjer et medlem til porten, `NullHubSpotUpload`, `RecordingHubSpotUpload` og `ServiceBusHubSpotUpload`, og S1
indfører den fælles samtykkeregel og sendevej. S2's skrivning og tests kan bygges, mens S1 er i review, så de to
overlapper, men merges i rækkefølge. P1-P4 er besluttet (§6), og PLAT-610 sender aldrig `auto_ai_svar__c`. Ingen af dem afhænger af
PLAT-543 eller PLAT-600. DoD'en (P4) kræver begge og en release-dev, som René kører.

### 4.5 PLAT-607 arbejdsordre (2026-10-20)

Til Renés go, og ingen implementer starter før det. PLAT-607 (uden husstand og forbrugsgæld, se PLAT-651) sender resten af det, v4's `Omlægningsberegner_v5`-flow
sender ([01 §3.1](01-v4-hubspot-upload.md#31-contact-initial-lead-submitinitiallead--submitinitialleadmulti)), undtagen
`auto_ai_svar__c`, efter Renés fire beslutninger fra 2026-10-20 (§6). .NET-stierne udelader `apps/api/src/FinoboPlatform.`,
og "#536" er PLAT-644's branch, som merges først. v4-stierne er i v4-repoet på samme commit som [01](01-v4-hubspot-upload.md).
Sandboxen er læst 2026-10-20 med `hubspot-get-property` (portal `149544227`, `accountType: SANDBOX`), kun læsning.

#### 4.5.1 Beregnings-endpointet

| | Evidens |
| --- | --- |
| Endpoint | `POST /calculators/refinancing/public` (`Api/Modules/Calculators/CalculatorsEndpoints.cs:31-34`). Webben kalder det lige efter OTP, før økonomitjekket og resultatet (`docs/platform-flows.md:586`). Ingen webkalder endnu (`docs/platform-flows.md:1003`) |
| Kalderen | ingen session, men bag proof-cookien (`.RequirePhoneVerifiedProof()`, linje 34), som handleren aldrig læser (linje 52-53) |
| Svaret | de syv tal fra `RefinancingFigures.Of(calculated.Result)`, gemt ingen steder (linje 62-64) |
| E-mail | **mangler**. Requesten bærer kun `propertyValue`, `valueSource`, `zipCode` og `loans` (`Api/Modules/Calculators/Requests/RefinancingCalculatorRequest.cs:17-45`), og proof'en kun `Phone` og `ExpiresAt` (`Core/Auth/Proofs/PhoneVerifiedProof.cs:8`) |
| Marketing-samtykke | **mangler** af samme grund. Hver skrivning kan oprette kontakten (`HubSpotUpload/HubSpot/ContactWriteHandler.cs:28`), så `MarketingConsentGate.WriteAsync` fra #536 (`Api/HubSpot/MarketingConsentGate.cs:10`) skal også sidde her |
| Den signed-in rute | `POST /calculators/refinancing` binder samme `RefinancingCalculatorRequest` (linje 38 og 55). Den er ikke en del af v4's flow og sender intet |

E-mail og samtykke kommer på requesten (F1 a), boligdataene også (F2 a, §6). Endpointet regner derefter, giver resultatet til `IHubSpotUpload` bag
samtykke-gaten og svarer webben med det samme resultat. Porten venter kun på afsendelsen til køen (højst 5 s) og kaster
aldrig, så webben får altid sit svar. Hver genberegning køer en ny skrivning, og den seneste vinder. Intet gemmes til senere.

Beslutning 1 kræver ingen kode: AI-teksterne er tomme (`Api/Modules/Calculators/Responses/PublicRefinancingCalculatorResponse.cs:15-16`),
og public-ruten gemmer ingen audit. Når en tekst en dag skrives, hører dens audit ikke til PLAT-607.

#### 4.5.2 Hvor API'et har data pr. gruppe

| Gruppe | Første endpoint med data | Med e-mail og samtykke | I beregnings-requesten i dag |
| --- | --- | --- | --- |
| Bolig | `POST /address/enrich` (`Api/Modules/Address/AddressEndpoints.cs:41-51`), uden e-mail | `POST /onboarding/create-account`, `property` (`Api/Modules/Onboarding/Requests/CreateAccountRequest.cs:28-30`), efter trin 4 og kun ved kontooprettelse | kun `zipCode`, `propertyValue` og `valueSource` |
| Resultat | beregnings-endpointet (`CalculatorsEndpoints.cs:62`). Økonomitjekket ekkoer en del (`AcceptedCalculation`), og create-account regner igen | create-account | ja, beregnes der |
| Lån | beregnings-endpointet, 1-4 lån (`Api/Modules/Calculators/CalculatorFieldRules.cs:10-13`) | create-account, `loans` | ja |
| Formål | create-account, `goals` (`Api/Modules/Onboarding/Requests/GoalInput.cs:14-24`) | create-account | nej |
| Husstand, løn, bank og forbrugsgæld | **intet endpoint**. `LoanInput.Category` tillader kun `realkredit` og `banklaan` (`LoanInput.cs:22-25`) | | nej |
| Raadtilbolig-fakta (vurdering og dens dato, handel, opførelses- og ændringsår, zone, m²-pris, energimærke, CVR) | **intet**: bindingen af `/v2/bolig` læser dem ikke (`Infrastructure/Raadtilbolig/Payloads/HousingQueryV2.cs:11-54`). Den offentlige vurdering læses kun ind i værdistigen | | nej |

#### 4.5.3 Property-map

Fælles regler:

- **Kun nøgler med en værdi** sendes (`ContactProperties.Set`), så et felt aldrig tømmes.
- **Tal** skrives med invariant kultur, uden tusindtalsseparator og efterstillede nuller. 0 udelades på v4's 13 tal- og
  5 datofelter (`server/features/hubspot/buildContactProperties.ts:14-45`). Figurerne er allerede hele kroner.
- **Datoer** er midnat UTC i epoch ms, samme formel som `LeadWrite.MarketingEventDate` (`HubSpotUpload/Writes/LeadWrite.cs:52-56`),
  som flyttes til én fælles hjælper.
- **Enum-værdier** er option-værdierne målt i sandboxen. En ukendt option eller property giver 400, som handleren
  dead-letterer, så hele skrivningen mistes (`docs/api/shared/hubspot-upload.md`, "Rejected"). Hver mapping får en
  unit-test mod de målte værdier.
- **Primært lån** er første `realkredit`, ellers første lån (`server/features/leads/submitInitialLeadMulti.ts:118-119`).
- **`max(0, …)`** på besparelse, nedskrivning og friværdi kræver ingen kode, fordi motoren aldrig giver negative tal
  (`Calculator/Refinancing/Equity/EquityPosition.cs:25`, `Calculator/Refinancing/Profiles/ProfileOutcome.cs:56-57`).
- **Hver skrivning** sætter også `konverteringspunkt__c = "Platform_Onboarding"` (`ContactWrite.ConversionPoint`).

**Bolig (S1).** Kilde: `EnrichedPropertyInput` efter F2 a, besluttet (felterne i `Api/Modules/Address/Responses/EnrichedPropertyFields.cs:17-47`).

| Property | Sandbox | Kilde | Transformation |
| --- | --- | --- | --- |
| `address`, `city` | text | `Address`, `City` | trimmet |
| `zip` | text | `ZipCode` | som tekst |
| `company` | text | `Address`, `ZipCode`, `City` | `"{address}, {zip} {city}"` (`submitInitialLeadMulti.ts:106-107`) |
| `auto_boligtype__c`, `kunde_boligtype__c` | textarea | `PropertyType` | den danske label, som den er (`Infrastructure/Raadtilbolig/Mapping/PropertyTypes.cs:11-19`) |
| `auto_kvm_bolig__c`, `kunde_kvm_bolig__c` | number | `SquareMeters` | 0 udelades |
| `kunde_boligv_rdi__c` | number | `RefinancingCalculatorRequest.PropertyValue` | 0 udelades |
| `country` | text | sendes allerede af `LeadWrite` | |
| `mobilephone` | phonenumber | | sendes aldrig (René, 2026-10-15) |

Requesten bærer én version af boligtype og areal, så `auto_*` og `kunde_*` får samme værdi. v4 skelnede mellem Resights
og kundens rettelse (`submitInitialLeadMulti.ts:182-189`).

**Resultat og primært lån (S2).** Kilde: `Core/Modules/Calculators/RefinancingFigures.cs`, requesten og dens `LoanInput`.

| Property | Sandbox | Kilde | Transformation |
| --- | --- | --- | --- |
| `friv_rdi_ekstern__c` | textarea | `FreeEquity` | 0 udelades |
| `resultat_bolig_vardi__c` | number | `PropertyValue` | 0 udelades |
| `boligv_rdi_ekstern__c`, `boligv_rdi__c` | number | `PropertyValue`. v4 tog den offentlige vurdering først (`submitInitialLeadMulti.ts:167-174`), se F5 | 0 udelades |
| `boligg_ld_ekstern__c`, `kunde_restg_ld__c` | number | summen af alle låns `RemainingDebt` (v4 `server/features/calculation/multiLoanCalculation.ts:138`) | 0 udelades |
| `m_nedlig_besparelse_ekstern__c`, `arlig_besparelse_ekstern` | textarea | `MonthlySavings`, `YearlySavings` | heltal som tekst |
| `resultat__potentiel_nedsk_ring_i_restg_l_2` | text | `DebtReduction` | heltal som tekst |
| `realkreditl_n_type_ekstern__c` | textarea | primært låns `RateType` | `fast` giver `Fast`, `variabel` giver `Variabel`, ellers udeladt |
| `auto_rentetype__c`, `kunde_rentetype__c` | select: `Fast`, `Variabel`, `Rentetilpasning` | primært låns `RateType` | som ovenfor (`submitInitialLeadMulti.ts:190-193,218-223`) |
| `realkreditl_n_rente_ekstern__c`, `kunde_rentesats__c` | number | primært låns `InterestRate` | 0 er gyldig |
| `realkreditl_n_l_betid_r_ekstern__c`, `kunde_l_betid__c` | number | primært låns `RemainingTermYears` | 0 udelades |
| `auto_ai_svar__c` | textarea | | sendes aldrig (beslutning 1) |

**Lån (S3).** Kilde: `LoanInput` (`Api/Modules/Onboarding/Requests/LoanInput.cs:13-84`) og `RefinancingResult.Current.LoanMonthlyPayments`
(`Calculator/Refinancing/Current/CurrentPosition.cs:7-9`), afrundet med `DisplayRounding.Nearest`. Et realkreditlån får slot
`n` efter sin plads blandt realkreditlånene, ikke blandt alle lån (`server/features/hubspot/mapping/hubspotMultiLoan.ts:80-90`).

| Property | Sandbox | Kilde | Transformation |
| --- | --- | --- | --- |
| `friv_rdi_bolig_1` | number | `FreeEquity` | |
| `antal_g_ld_i_realkredit_bolig_1` | select: `1`, `2`, `3` | antal realkreditlån | som tekst. `4` findes ikke, og beregningen tager højst 3 `realkredit`-lån (F4 d, S0) |
| `g_ld_i_realkredit_{n}`, `realkredit_rente_bolig_1__lan_{n}`, `realkredit_lbetid_bolig_1_lan_{n}` | number | `RemainingDebt`, `InterestRate`, `RemainingTermYears` | |
| `realkredit_ydelse__pr_mdr__bolig_1__lan_{n}` | number | lånets ydelse fra motoren | renten alene ved afdragsfri, ellers annuitet, som v4 (`hubspotMultiLoan.ts:92-95`) |
| `realkredit_med_uden_afdrag__bolig_1__lan_{n}` | select: `Med afdrag`, `Uden afdrag` | `Repayment` | `afdragsfri` giver `Uden afdrag`, ellers `Med afdrag` |
| `realkredit_lanetype_lan_{n}_bolig_1` | select: `Fastforrentet` (label Fast), `Variabel`, `Andet` | `RateType` | `fast` giver `Fastforrentet`, `variabel` giver `Variabel`, ellers `Andet` (`shared/mapLoanProductToHubSpot.ts:92-101`) |
| `realkredit_variabel_rente_bolig_1__lan_{n}` | select: `F-kort`, `F1`, `F3`, `F5`, `Danske Bolig Fri`, Nordea (slot 1 `Nordea Bolig Puls (Nordea Bolig Plus)`, slot 2-3 `Nordea Bolig Plus`), `Rentemax`, `Andet` | `VariableSubtype` | `F_KORT` giver `F-kort`, `F1`, `F3` og `F5` som de er, `RENTE_MAX` giver `Rentemax`, `OTHER` giver `Andet`. `F2`, `F4`, `F10`, `FLEX_T` og `FLEX_LIFE` har ingen option og giver `Andet` (rutinevalg) |
| `realkredit_anden_variabel_rente_type_bolig_1__lan_{n}`, `anden_lanetype_bolig_1__lan_{n}` | text | `OtherVariableRateType`, eller subtypen, når den giver `Andet` | samme tekst i begge (`hubspotMultiLoan.ts:67-73`) |
| `refinansieringsdato_bolig_1__lan_{n}` | date | `RefinancingDate` | midnat UTC i epoch ms |
| `note_til_realkreditlan` | textarea | `Note` | sidste realkreditlån med en note |
| `g_ld_i_boliglan` | select: `Ja`, `Nej` | om der er et `banklaan` | |
| `boliglan_storrelse`, `boliglan_rente`, `boliglan_lbetid`, `boliglan_ydelse__pr_mdr_` | number | første `banklaan` | som realkredit |
| `boliglan_meduden_afdrag` | select: `Med afdrag`, `Uden afdrag` | `Repayment` | som realkredit |
| `boliglan_lanetype` | select: `Fastforrentet`, `Variabel`, `Andet` | `RateType` | udeladt uden rentetype. v4 sætter kun `Andet` for realkredit |
| `note_til_boliglan` | text | `Note` | |
| `banklan_1_storrelse`, `banklan_1_rente`, `banklan_1_ydelse__pr_mdr_` | number | andet `banklaan` | størrelse og ydelse kun over 0, rente fra 0 (`hubspotMultiLoan.ts:155-169`). Et tredje banklån udelades |
| `boliglan_brugt_til`, `boliglan_brugt_til__andet` | select: `Klimalån`, `Boligkøb`, `Renovering`, `Andet`, og text | **ingen kilde**: `LoanInput` har intet formål (F3) | |

**Husstand, bank, formål og forbrugsgæld (PLAT-651, uden for PLAT-607).** Ingen kilde i API'et i dag (F3 c). v4:
`server/features/hubspot/mapping/mapOnboardingToContactProperties.ts:43-118` og `mapConsumerDebtToContactProperties.ts:24-56`.

| Property | Sandbox | v4's transformation |
| --- | --- | --- |
| `beregner_personer_i_husstanden` | select: `1`, `2` | antal voksne som tekst |
| `beregner_personer_i_husstanden_born` | select: `0` til `10` | antal børn som tekst. v4 udelod 10 (`mapOnboardingToContactProperties.ts:54-62`), som sandboxen nu har |
| `beregner_voksen_{1,2}_lon_for_skat` | number | bruttoløn pr. måned over 0. Voksen 2 kun med to voksne |
| `beregner_voksen_{1,2}_lon_efter_skat` | number | v4's netto-estimat (`shared/estimateNetMonthlySalary.ts`), en skatteberegning, der skal porteres |
| `beregner_indbetaler_til_faste_udgifter` | number | faste udgifter pr. måned over 0 |
| `beregner_voksen_1_nuvaerende_bank` | select, 79 options (52 synlige). Label `SJF Bank` har værdien `Sparekassen Sjælland-Fyn` | option-værdien |
| `beregner_formaal_med_forloebet` | textarea | v4-label, eventuelt `" - <fri tekst>"` på højst 120 tegn. `GoalInput.Kind` har andre værdier end v4's seks labels |
| `beregner_{billan,su_lan,forbrugslan,tillaegslan,skattegaeld}_{1,2}_{storrelse,rente,ydelse__pr_mdr_}` (30) | number | højst to pr. type. Størrelse og ydelse afrundet og over 0, rente fra 0 og kun med en størrelse |

**Raadtilbolig-fakta (S6).** Kilde: Raadtilbolig, de fem uden felt udelades (F5, §4.5.5). v4: `submitInitialLeadMulti.ts:224-245`.

| Property | Sandbox |
| --- | --- |
| `auto_seneste_vurderingsbel_b__c`, `auto_gns_m2_pris_i_omr_det__c` | number. 0 udelades |
| `auto_seneste_vurderingsdato__c`, `auto_senest_handel__c` | date |
| `auto_opf_rsels_r__c`, `auto_ndrings_r__c` | date. Året bliver 1. januar UTC |
| `auto_by_landzone__c` | select: `Byzone`, `Landzone`. Motorens zone er storby eller ukendt (`Calculator/Refinancing/Inputs/PropertyZone.cs:4-11`) og kan ikke bruges |
| `auto_energim_rkning__c` | textarea |
| `auto_cvr_pa_adressen__c` | select: `Ja`, `Nej` (plus de skjulte `Selvstændig` og `Udlejning`) |

**Uden for PLAT-607:** custom eventet (PLAT-620), `Diamant: Selvbook` (PLAT-600) og `mobilephone` (droppet). Resten af v4's
lead sendes allerede af `LeadWrite`, `VerifiedPhoneWrite` og `EconomicCheckWrite`.

**Sandboxen 2026-10-20:** 125 af PLAT-607's 145 properties findes, alle skrivbare. De 20 manglende er realkredit-slot 4 og 5,
10 hver: `g_ld_i_realkredit_{n}`, `realkredit_rente_bolig_1__lan_{n}`, `realkredit_lbetid_bolig_1_lan_{n}`,
`realkredit_ydelse__pr_mdr__bolig_1__lan_{n}`, `realkredit_med_uden_afdrag__bolig_1__lan_{n}`,
`realkredit_lanetype_lan_{n}_bolig_1`, `realkredit_variabel_rente_bolig_1__lan_{n}`,
`realkredit_anden_variabel_rente_type_bolig_1__lan_{n}`, `anden_lanetype_bolig_1__lan_{n}` og
`refinansieringsdato_bolig_1__lan_{n}`. Oprettes de, skal typerne og options kopiere slot 3. De oprettes aldrig, fordi beregningen højst tager 3 `realkredit`-lån (F4 d, S0).

#### 4.5.4 Slices

Sub-tasks under PLAT-607, hver med sin PR ind i `integration/PLAT-596-hubspot-upload`. S0, S1, S2, S3 og S6 er merget (#540, #539, #544, #542, #545). Linjetallene er med
tests og docs. F1 a, F2 a og F4 d er besluttet (§6).

| # | Jira | Jira-titel | Branch | Indhold | Rører | Afhænger af | Ca. linjer |
| --- | --- | --- | --- | --- | --- | --- | --- |
| S0 | PLAT-645 | "Cap the calculation at three mortgage loans" | `feat/PLAT-645-calculation-three-loans` | **Merget 2026-10-20 (#540, `51022bfc`).** Højst 3 `realkredit`- og 2 `banklaan`-lån på begge beregnings-ruter, og array-`maxItems` 5 udledt af de to lofter (F4 d; René valgte 3 + 2, fordi det gamle `MaxLoans = 4` talte hele arrayet, også banklån). Kontraktændring (`contract-breaking-change`). Slot 4 og 5 oprettes aldrig | `Api/Modules/Calculators/CalculatorFieldRules.cs`, `apps/api/openapi.json`, `packages/api-contracts/generated/`, Bruno, tests, docs | intet. Uafhængig af #536 og S1 | 100-200 |
| S1 | PLAT-646 | "Queue the property data for HubSpot when the calculation runs" | `feat/PLAT-646-calculation-property-to-hubspot` | **Merget 2026-10-20 (#539, `4e112fbb`).** En `PublicRefinancingCalculatorRequest`-subtype overstyrer basens `Validate`, og 32 KB-loftet på `enrichmentData` deles via `EnrichedPropertyInput.ValidateEnrichmentData`. De fælles dele, én gang: `CalculationSubmission` (e-mail, bolig, værdi og lån), `RecordCalculationAsync` på porten, `CalculationWrite` og kaldet i `PublicRefinancingCalculatorAsync` bag `MarketingConsentGate`. `CalculatorsModuleStartup` registrerer `NullHubSpotUpload` med `TryAdd`, og `AddHubSpotUpload` kommer før (`Program.cs:46` og `:53`). Kontrakten får `email`, `consents` og `property`. Properties: bolig-tabellen | `Core/HubSpotUpload/` (port, null, submission), `Api/Modules/Calculators/` (endpoint, request, startup), `HubSpotUpload/Writes/`, `HubSpotUpload/ServiceBus/ServiceBusHubSpotUpload.cs`, `apps/api/openapi.json`, `packages/api-contracts/generated/`, `bruno/Calculators/Refinancing calculator (public).bru`, tests (`CalculatorEndpointTests`, ny `CalculationWriteTests`, `ServiceBusHubSpotUploadTests`, `RecordingHubSpotUpload`), `docs/api/modules/calculators.md`, `docs/api/shared/hubspot-upload.md` | #536 (PLAT-644). Kan køre parallelt med S0 | 550-650 |
| S2 | PLAT-647 | "Send the calculation result to HubSpot" | `feat/PLAT-647-calculation-result-to-hubspot` | **Merget 2026-10-20 (#544).** Resultatfelterne, `friv_rdi_bolig_1` og fallback til det primære lån. Tabellen resultat og primært lån. `CalculationSubmission` får `RefinancingFigures`. Ingen kontraktændring | `CalculationWrite`, submissionen, én linje i endpointet, tests, `docs/api/shared/hubspot-upload.md` | S1 | 250-350 |
| S3 | PLAT-648 | "Send the loans with the calculation to HubSpot" | `feat/PLAT-648-calculation-loans-to-hubspot` | **Merget 2026-10-20 (#542).** Realkredit-slot 1-3, første `banklaan` i `boliglan_*` og andet i `banklan_1_*`, `[MaxLength(2000)]` på noten og `[MaxLength(120)]` på `otherVariableRateType` (kontraktbrydende). Låne-tabellen: realkredit-slot 1-3, to banklån, enum-mappingen og datoen. Submissionen får låneydelserne fra motoren. Datoformlen deles med `LeadWrite`. Ingen slot 4-5 | som S2, plus `LeadWrite.cs` | S1. Merges efter S2 | 400-550 |
| S6 | PLAT-649 | "Send Raadtilbolig's property facts with the calculation to HubSpot" | `feat/PLAT-649-calculation-property-facts-to-hubspot` | **Merget 2026-10-20 (#545; #557 lader Bruno ekkoe Enrichs `property`).** Fakta gemmes server-side i `property_enrichment_cache` med `property.enrichmentData.slug` som nøgle, og et miss henter igen under eget `lookupTimeout`. S6 er eneste sætter af `boligv_rdi*`. Raadtilbolig-fakta, som Raadtilbolig leverer, og `boligv_rdi_*` fra den offentlige vurdering. Starter med en read-only spike: ét dev-GET af `/v2/bolig` for en villa og en ejerlejlighed, gemt som fixture (hvilke fakta kommer, og er `address_slug` lig request-slug'en). Fakta gemmes server-only i `property_enrichment_cache`-rækken (F5.1 b), læses ved beregningen og hentes igen ved et miss. Nøglen er `property.enrichmentData.slug` (F5.2 b). De fem uden kilde udelades (F5.3 c). Se §4.5.5 | `Infrastructure/Raadtilbolig/` (payload og mapper), enrichment, `CalculationWrite`, tests, docs | S1 og spiken | 300-400 (studiet: a 250-350, b +50), usikkert før spiken |
| FE | PLAT-650 | "Web: send email, consents and property with the calculation, and cap mortgage loans at three" | (frontend) | Webben sender `email`, `consents` og `property` og lader brugeren indtaste højst 3 realkreditlån | `apps/web`, rører vi ikke | S0 og S1's kontraktændringer | |

**S4 og S5 er ude.** Husstand, løn med netto-estimat, faste udgifter, bank og formål (tidligere S4) og de 30 forbrugsgælds-felter
(tidligere S5) ligger i **PLAT-651** (Task under PLAT-596, blokeret af PLAT-249). Det er ikke en prod-blokker (René 2026-10-20) og
venter på, at husstanden lander (`integration/PLAT-249-household`) og webben kobler den på onboarding.

**Rækkefølge.** S0 og S1 kan køre parallelt: S1 venter på #536, S0 gør ikke. S1 indfører porten, skrivningen og kaldestedet, og
derefter kan S2, S3 og S6 bygges parallelt. S2 og S3 rører samme `CalculationWrite` og docs-tabel, så de merges i beslutning 4's
rækkefølge: S2, så S3. Prod (beslutning 3) kræver S0-S3, S6 og P2's prod-workflow-ændring, men ikke PLAT-651. Slot 4 og 5 behøver
ingen prod-properties, fordi de aldrig oprettes.

**Svarene på F1, F2 og F4** (René 2026-10-20): F1 a og F2 a lægger `email`, `consents` og `property` på beregnings-requesten (S1), og
F4 d sænker maksimum til 3 `realkredit`- og 2 `banklaan`-lån (S0). De to kontraktændringer får hver en del af frontend-sub-tasken PLAT-650. Vi rører aldrig `apps/web`.

**Verificerbart pr. slice.** Unit: skrivningen giver præcis tabellens nøgler og værdier, og hver enum-værdi er blandt de
målte options. Kontrakttest: givet marketing-samtykke giver én skrivning med requestens e-mail, afslået giver ingen, og
svaret er uændret i begge tilfælde. `openapi.json`-diff'en viser kun slicens felter. Live som PLAT-610 efter P5.

Rutinevalg, som René kan vende:

- **Én skrivning pr. beregning**, som alle grupper lægger properties i, så en beregning er én besked og handleren er uændret.
- **De fem bolig-felter fra lånene** (`auto_rentetype__c`, `kunde_rentetype__c`, `kunde_rentesats__c`, `kunde_l_betid__c`,
  `kunde_restg_ld__c`) kommer i S2, fordi de deler reglen om det primære lån med `realkreditl_n_*`.
- **En egen request-type til public-ruten**, så den signed-in rute ikke får felter, den ikke læser.
- **Variable subtyper uden HubSpot-option** giver `Andet` med subtypen som tekst, som v4 gør for et variabelt produkt uden
  option (`shared/mapLoanProductToHubSpot.ts:58-63`).

#### 4.5.5 F5: hvordan API'et beholder auto_*-felterne

Læsestudie 2026-10-20, besluttet samme dag (beslutningskolonnen). Webbens ekko af `enrichmentData` og typede felter i enrich-svaret er ude (René, 2026-10-20).
Intet er kaldt live. Feltlisten for `/v2/bolig` er Raadtilboligs egen OpenAPI v2.0.0 fra 2026-08-07, gemt i Fastify-tiden
(`git show 2fd6bb21:apps/api/src/modules/address/raadtilbolig/raadtilbolig.openapi.json`). Repoet har intet optaget
`/v2/bolig`-svar: harnessen optager kun rates (`apps/api/tests/FinoboPlatform.IntegrationTests/Harness/RecordedRaadtilbolig.cs:9`).

**Enrichment-flowet i dag**

| | Evidens |
| --- | --- |
| Kald | Webben sender søgeforslagets slug til `POST /address/enrich` (`apps/web/src/features/onboarding/onboarding.queries.ts:28-30`) i trin 2, før OTP i trin 5-6 (`docs/platform-flows.md:454-458`). Endpointet er anonymt, kun rate-limited (`Api/Modules/Address/AddressEndpoints.cs:24-26,41-51`) |
| Hentes | `GET v2/bolig/{slug}` (`Infrastructure/Raadtilbolig/RaadtilboligClient.cs:50-51`). Bindingen har 11 felter (`Infrastructure/Raadtilbolig/Payloads/HousingQueryV2.cs:11-54`), og resten af svaret smides væk (`JsonSerializerDefaults.Web`, `RaadtilboligTransport.cs:21`). Resights bruges ikke |
| Til webben | De navngivne felter adresse, postnummer, by, type, areal, estimat, signal, `bbrNumber` og `enrichmentData` (`Api/Modules/Address/Responses/EnrichedProperty.cs:33-49`). Blobben er seks korte strenge: provider, formelversion, slug, signal, rå type og overdragelsestype (`Infrastructure/Raadtilbolig/Mapping/RaadtilboligMapper.cs:115-126`) |
| Gemmes | Core-`EnrichedProperty` som jsonb i `property_data`, altså den mappede delmængde og ikke rå-svaret (`Core/Modules/Address/Enrichment/EnrichedProperty.cs:6-7`, `Infrastructure/Persistence/Address/EnrichmentCacheRepository.cs:90-97`). Den offentlige vurdering er kun med, hvis den blev værdistigens trin |
| Nøgle og levetid | Kolonnerne `id`, `address`, `bbr_number`, `property_data`, `created_at` og `expires_at` (`apps/api/tools/FinoboPlatform.Migrator/Sql/Schema/20260616000000_initial_schema.sql:300-307`). `address` er den trimmede request-slug (`Core/Modules/Address/AddressService.cs:41`) og unik (`20260828130000_property_enrichment_cache_one_row_per_address.sql:21-22`). Rækken lever 180 dage (`AddressService.cs:15`), og opslaget tager kun `expires_at > now` (`EnrichmentCacheRepository.cs:65`). Intet fejer udløbne rækker væk, men en ny enrich overskriver rækken |
| Læses af | Kun `AddressService.EnrichAsync` (`AddressService.cs:47`). `FindAsync` kaster aldrig og giver null ved miss, udløb, gammel form og DB-fejl (`Core/Modules/Address/Interfaces/IEnrichmentCache.cs:11-13`). En fejlet skrivning logges og er ikke fatal (`EnrichmentCacheRepository.cs:50-53`) |
| Blobben tilbage | Valgfri på `EnrichedPropertyInput` (`Api/Modules/Onboarding/Requests/EnrichedPropertyInput.cs:37-39`). Create-account tjekker kun størrelsen (`CreateAccountRequest.cs:54-60`) og gemmer fem felter uden blobben (`Infrastructure/Persistence/Rpc/OnboardingRows.cs:17-27`). Intet læser den, og `EnrichedProperty.cs:61-66` forbyder at læse et felt ud af den på en klients vegne |

**Identitet ved beregningen.** Efter F2 a bærer requesten `property`. Søgeforslagets slug, som er cachens nøgle, er ikke
med. Nøglekandidater er `bbrNumber` (påkrævet og nullable, `apps/api/openapi.json:1778`) og den valgfri
`enrichmentData.slug`. Nøglen er lige så troværdig som resten af `property`: kalderen vælger boligen, og serveren
garanterer kun, at fakta er Raadtilboligs for den nøgle. Det er nok. Enrich henter de samme data for enhver slug uden
login, et opslag kun i cachen kalder aldrig Raadtilbolig, og en falsk nøgle giver kun kalderens egen kontakt en anden
boligs fakta.

**De ni fakta i `/v2/bolig`.** "Ingen" betyder, at intet af specens 170 schemas har et felt om energi, zone, CVR eller
m²-pris.

| Property | Felt i specen | Bundet i dag | Leveres |
| --- | --- | --- | --- |
| `auto_seneste_vurderingsbel_b__c` (og `boligv_rdi_*`) | `latest_property_valuation` | ja (`HousingQueryV2.cs:41-42`), men gemmes kun som estimat | ja |
| `auto_seneste_vurderingsdato__c` | `latest_valuation_year`, et heltal | nej | kun året, ikke v4's dato |
| `auto_senest_handel__c` | `current_purchase_date` (og `current_transfer_date`) | nej | ja |
| `auto_opf_rsels_r__c` | `building_construction_year` | nej | ja |
| `auto_ndrings_r__c`, `auto_by_landzone__c`, `auto_gns_m2_pris_i_omr_det__c`, `auto_energim_rkning__c`, `auto_cvr_pa_adressen__c` | ingen | | nej |

Svaret er delvist: tre ja, vurderingsdatoen kun som år og fem nej, ifølge en spec fra 2026-08-07. Om live-svaret har
flere felter, kan kun en spike vise: ét `GET /v2/bolig/{slug}` på dev for en villa og en ejerlejlighed, gemt anonymiseret
som fixture, med nøglerne sammenlignet med specen og `address_slug` med den slug, der blev spurgt med (afgør nøgle b).

**Levetiden kræver ingen ændring.** 180 dage overlever et flow på minutter. Et miss kræver, at enrichens cache-skrivning
fejlede, eller at enrich svarede fra en række lige før dens 180. dag.

**F2.** Mekanismen kunne også levere F2's bolig (cachen har adresse, by, type og areal), men F2 a står. Den kan dog give
`auto_boligtype__c` og `auto_kvm_bolig__c` Raadtilboligs værdi, mens `kunde_*` tager requestens, som v4 skelnede (§4.5.3).

| # | Mulighed | Evidens | Kontrakt | Ny tabel | Ca. linjer | Fejlmode | Beslutning |
| --- | --- | --- | --- | --- | --- | --- | --- |
| F5.1 a | **Fakta i cachen.** Bindingen får tre felter mere, Core-`EnrichedProperty` et server-only `facts`-objekt, som havner i `property_data`, og beregningen læser det med `IEnrichmentCache.FindAsync` | `EnrichedProperty.From` kopierer kun navngivne felter, så enrich-svaret er uændret. `IEnrichmentCache` findes kun med en connection string, så ruten resolver den som `AddressService` (`Api/Modules/Address/AddressModuleStartup.cs:20-25`) | kun nøglen (F5.2) | nej. S6's migration tømmer cachen, som `20260828130000` gjorde (linje 19) | 250-350 | Ved et miss mangler fakta i den skrivning. Beregning og svar er uændrede, og intet HubSpot-felt tømmes (§4.5.3) |Fravalgt til fordel for b |
| F5.1 b | Som a, og et miss henter igen med `AddressService.EnrichAsync` | `AddressService.cs:35-58` gør det allerede for enrich | som a | nej | a + 50 | Et miss koster op til 10 s (`docs/api/reference/raadtilbolig.md:41`), og to exceptions skal fanges. Efter "Build for now" først, når et miss er set |**Valgt** (René 2026-10-20). Fakta ligger i cache-rækken, server-only, og et miss henter Raadtilbolig igen |
| F5.1 c | Hent `/v2/bolig` ved hver beregning, og gem intet | `RaadtilboligClient.cs:40-58` | som a | nej | 200-300 | Et Raadtilbolig-kald pr. beregning og genberegning, op til 10 s uden et budget som rates' 3 s (`raadtilbolig.md:48-50`), og et udfald giver ingen fakta |Fravalgt |
| F5.1 d | En række bundet til proof'en | Enrich ligger før OTP (`docs/platform-flows.md:454-458`), så der er ingen proof, når fakta hentes. "Indtil Bekræft e-mail gemmer vi intet om kunden" (`:467-469`) holder ikke længere | nej | **ja**, kræver Renés godkendelse | 400+ | Passer ikke til flowets rækkefølge |Fravalgt |
| F5.2 a | **Nøgle:** ny `addressSlug` på public-requesten | Cachens nøgle, unik, og webben har den ved enrich (`onboarding.queries.ts:29`) | ja, ét felt i S1's kontraktændring og frontend-sub-tasken | nej | 20-40 | En ukendt slug giver et miss |Fravalgt |
| F5.2 b | **Nøgle:** `property.enrichmentData.slug` | Sat fra svarets `address_slug` (`RaadtilboligMapper.cs:122`), ikke fra request-slug'en | nej, men blobben skal ekkoes, og `EnrichedProperty.cs:61-66` omskrives | nej | 10-20 | Er `address_slug` forskellig fra request-slug'en, er hvert opslag et miss. Uvist før spiken |**Valgt** (René 2026-10-20): "An echo of just the slug is fine. I just wouldn't want to echo the whole property json object." Sluggen rejser allerede som `property.enrichmentData.slug` (F2 a), så der kommer intet nyt felt |
| F5.2 c | **Nøgle:** `property.bbrNumber` (BFE) | Egen kolonne `bbr_number` uden index (`initial_schema.sql:303`) | nej ud over F2 a | nej, men et index og en ny metode på `IEnrichmentCache` | 50-80 | Flere adresser kan dele en BFE, så den nyeste række vinder (vurdering og handel er pr. BFE). Null for lejeboliger giver ingen fakta |Fravalgt. René: "Usually I would have taken c, since it's an index on a number, which is really cheap. Unfortunately not all addresses have a bbrNumber, so we have to do b" |
| F5.3 a | **De fem uden kilde:** spørg Raadtilbolig, om et andet endpoint har dem | Specen har dem ikke | ukendt | nej | ukendt | Venter på RTB |Fravalgt |
| F5.3 b | **De fem uden kilde:** en anden kilde pr. fakta. v4's Resights findes ikke i API'et | v4: `submitInitialLeadMulti.ts:224-245` | nej | ukendt | ukendt | En ny integration pr. kilde |Fravalgt |
| F5.3 c | **De fem uden kilde:** udelad dem | Beslutning 3 kræver alle felter før prod | nej | nej | 0 | De fem felter mangler i HubSpot |**Valgt for nu** (René 2026-10-20): "For now, leave them out. It's not used for anything anyway." Undtagelse fra beslutning 3 |

### 4.6 Målformen

```mermaid
flowchart LR
    Web["apps/web"] -- "OTP og onboarding" --> Flow
    Web -- "tider og booking" --> Meet
    subgraph API["apps/api"]
        Flow["Otp og Onboarding"]
        Meet["Meetings"]
        Port["IHubSpotUpload<br/>Core-port, null som default"]
        Enq["HubSpotUpload<br/>enqueue"]
        Proc["HubSpotUpload<br/>ServiceBusSessionProcessor"]
        Tr["Infrastructure/HubSpot<br/>transport"]
    end
    Flow --> Port
    Meet -- "Diamant: Selvbook" --> Port
    Port --> Enq
    Enq -- "SessionId er hash af e-mail" --> SB[("Azure Service Bus<br/>kø med sessions")]
    SB -- "én session ad gangen" --> Proc
    Proc -.->|"efter 6 leveringer"| DLQ[("dead-letter-kø<br/>purges efter 30 dage")]
    Proc --> Tr
    Meet --> MB[("Postgres<br/>platform.meeting_booking")]
    Meet --> Tr
    Tr --> HS["HubSpot"]
```

API'et lægger hver contact-skrivning på køen i requesten og svarer uden at vente på HubSpot. Processoren tager én
session ad gangen, så en kontakts skrivninger kommer i rækkefølge. Efter 6 leveringer går beskeden til dead-letter-køen,
som Service Bus aldrig tømmer ([04 §3.4](04-levering-service-bus.md#34-dead-letter-køen)), så en daglig timer i
`HubSpotUpload` modtager og afslutter dead-letter-beskeder ældre end 30 dage i peek-lock (PLAT-621, #533, merget), fordi batch delete er `internal` i Azure.Messaging.ServiceBus 7.21.0.
At det virker på en session-køs dead-letter-kø med Data Receiver, og hvilken enqueue-tid den bruger, er
**uverificeret**. Meetings booker synkront og når kun uploaden gennem Core-porten, der er null uden uploaden.

### 4.7 Booking-arbejdsordre (2026-10-21)

Til Renés go, og ingen implementer starter før det. PLAT-543 (slice 7a), PLAT-601 (7b) og PLAT-600 (8) er den sidste
backend-blokker for ship-PR'et #549. Formen er §4.3 og beslutning 10, bygget for nu. .NET-stierne udelader
`apps/api/src/FinoboPlatform.`, og `tests/`, `bruno/` og `tools/` ligger under `apps/api/`. v4-stierne er i v4-repoet på
`ddb4a33` under `server/features/meetings/`. Sandboxen er læst 2026-10-21 (portal `149544227`, `accountType: SANDBOX`),
kun læsning, og intet er booket. Spørgsmålene BK1-BK6 står i §6.

#### 4.7.1 Det, der findes i dag

| | Evidens |
| --- | --- |
| Booking | `POST /meetings/book` er en stub. Endpointet kalder `IMeetingScheduler.BookAsync` (`Api/Modules/Meetings/MeetingsEndpoints.cs:45-56`), og `HubSpotMeetingScheduler` giver bookingen videre til `StubMeetingScheduler`, der svarer `booked` på den ønskede tid og intet kalder eller gemmer (`Infrastructure/HubSpot/Scheduler/HubSpotMeetingScheduler.cs:37-42`, `Core/Modules/Meetings/StubMeetingScheduler.cs:36-41`) |
| Kontrakten | Endelig siden PLAT-606: `firstName`, `lastName`, `email`, `phone`, `startsAt` og valgfri `posthogDistinctId` (`Api/Modules/Meetings/Requests/BookMeetingRequest.cs`), svaret `{ outcome, startsAt, endsAt }` med `booked` eller `already_booked` (`Responses/BookMeetingResponse.cs`). `InProgressException` (409) og `NotConfirmedException` (504) findes i `Core/Errors/`. Flowet er beskrevet i `docs/api/modules/meetings.md:19-50`. Rate limit `bookMeeting` 10/min/IP (`Api/Http/RateLimiting/RateLimits.cs:68`). Intet læser `posthogDistinctId` før PLAT-554 |
| Tiderne | `GET /meetings/slots` læser availability-siden (PLAT-542 #488 og PLAT-544 #513, begge Done): præcis én længde, ellers warning og 502 (`HubSpotMeetingScheduler.cs:25-31`), og en fast `AvailabilityTimeout` på 8 s (`HubSpotSchedulerClient.cs:22`). K1 gør den til `ReadTimeout` på 3 s for både tiderne og setup'en (A10) |
| Transporten | `HubSpotTransport` med `AttemptTimeout` 5 s og `TotalTimeout` 15 s (`Infrastructure/HubSpot/HubSpotOptions.cs:31-34`). Kun `GET` og read-only `POST` gentages (`HubSpotStartup.cs:118-123`). `HubSpotException` bærer status og `category`, ikke `subCategory` (`HubSpotErrorCodes.cs:6-36`). **Målt 2026-10-27:** se [05 §1](05-double-booking-guard.md#hvad-hubspot-dokumenterer-om-book-kaldet). |
| Wiring | Med token og slug registreres HubSpots scheduler, ellers stubben (`Api/Modules/Meetings/MeetingsModuleStartup.cs:12-25`, `Infrastructure/HubSpot/Scheduler/HubSpotSchedulerStartup.cs:28-40`). Dev, previews og staging har token og slug `rbossen` (`bicep/api.bicep:164-173`), så når PLAT-543 er merget, lander hver booking dér i Renés Office 365-kalender |
| Upload-porten | `IHubSpotUpload` har lead, telefon, økonomitjek og beregning, men ingen booking (`Core/HubSpotUpload/Interfaces/IHubSpotUpload.cs:6-20`). `AddHubSpotUpload` kommer før `AddMeetingsModule` (`Api/Program.cs:47` og `:58`). `Diamant` er en privat konstant i `HubSpotUpload/Writes/EconomicCheckWrite.cs:6` |
| Persistens | Ingen `meeting_booking`. Fejemønstret er `AuthFlowRetention.DeleteExpiredAsync` (`Infrastructure/Persistence/Auth/AuthFlowRetention.cs:10-13`), deny notes står i `tests/FinoboPlatform.IntegrationTests/Persistence/PolicylessTables.cs:39-65`, backend-scopet er `RunAsBackendAsync`, og poolen er 3 forbindelser pr. replika (`docs/api/reference/data-layer.md:32`) |

#### 4.7.2 Flowet, når alle slices er merget

```mermaid
sequenceDiagram
    participant W as apps/web
    participant M as Meetings
    participant DB as meeting_booking
    participant S as HubSpot Scheduler
    participant C as HubSpot CRM
    participant Q as IHubSpotUpload
    W->>M: POST /meetings/book
    M->>DB: sweep og insert pending med lease 60 s
    alt et andet forsøg for personen kører
        M->>DB: blocked, 409 in_progress
    else rækken er indsat
        M->>S: GET setup for linket
        M->>DB: reserver tiden på linkets længde, læs overlap
        alt booked med samme start
            M->>DB: blocked, svaret er already_booked
        else andet overlap med booked eller unknown
            M->>DB: blocked, 409 conflict
        else tiden er fri
            M->>S: POST book, højst 6 s
            M->>C: rådgiveren efter en 200, højst 3 s
            M->>DB: booked, rejected, failed eller unknown
        end
    end
    opt booked eller already_booked
        M->>Q: Diamant: Selvbook i køen
    end
    M-->>W: 200, 409, 502 eller 504
```

- **Nøglen** er HMAC-SHA256 af den trimmede, lowercasede e-mail med `Meetings--EmailKeySecret`. Uden hemmeligheden
  fejler bookingen lukket (D111), og der gemmes aldrig e-mail eller HubSpot-id.
- **Konflikten** afgøres efter overlap-reglen (§6, 2026-10-27 og 2026-10-30): et forsøg for personen, hvis lease
  stadig gælder, giver 409 `in_progress`, og en udløbet `pending` behandles som `unknown`. Et `booked` med samme start
  giver 200 `already_booked`, og ethvert andet overlap med personens `booked` eller `unknown` giver 409 `conflict`. En
  tid, der ikke overlapper, bookes. Hvert afvist forsøg får en `blocked`-række.
- **Svaret fra HubSpot:** 200 giver `booked`, en 4xx med en optaget tid 409 `conflict`, enhver anden 4xx 502
  `bad_gateway`, og en timeout, en netværksfejl, en 5xx eller et svar, der ikke kan læses, giver `unknown` og 504
  `not_confirmed`. Recovery udgik med K4.
- **Aflysningstjek og recovery** (**droppet 2026-10-27** med K4, PLAT-684) var samme opslag, v4 #8-#10: kontakten med
  `idProperty=email`, dens associations til meetings og batch read af `hs_meeting_start_time` og `hs_meeting_outcome`,
  matchet ±60 s. Hvilket møde der tæller, og hvornår "ikke fundet" tæller som slettet, var BK1 og BK2.
- **`Diamant: Selvbook`** køes efter begge 200-udfald. Porten kaster aldrig, så bookingens svar afhænger ikke af køen.
  Scheduler opretter selv kontakten (svaret har `contactId`, §4.3), og finder search den ikke endnu, giver create en 409,
  som handleren allerede behandler som transient.

**Sandbox-læsningerne 2026-10-21** (kun `mcp__hubspot_sandbox__*`-læsninger):

| §4.3 eller §5 | Læst | Status |
| --- | --- | --- |
| Casing af "aflyst" i `hs_meeting_outcome` | `hubspot-get-property` på meetings: `enumeration`, options `SCHEDULED`, `COMPLETED`, `RESCHEDULED`, `NO_SHOW` og `CANCELED`, `readOnlyValue: false` | **afgjort:** `CANCELED`, ét L. `RESCHEDULED` findes også (BK1) |
| Association contacts→meetings | `hubspot-get-association-definitions`: `HUBSPOT_DEFINED`, `typeId 199` (`0-1` til `0-47`) | **definitionen findes**. Om API'ets nøgle må læse den, er uverificeret: MCP-nøglen har langt flere scopes end API'ets (`bicep/README.md:712`) |
| `hs_meeting_start_time` | `datetime` | kan matches ±60 s |
| `leadtype__c`, `konverteringspunkt__c` | begge `string`/`text` uden options, skrivbare | `Diamant` og `Diamant: Selvbook` skrives som tekst |
| Forsvinder et slettet møde fra associations? Sætter en booking `SCHEDULED`? Hvornår vises associationen? Hvad svarer HubSpot for en optaget tid? | `hubspot-list-objects` på meetings giver 0 møder, og et book-kald er forbudt | **uverificeret.** Kun en rigtig booking kan vise det (BK5) |

#### 4.7.3 Slices

PLAT-543 og PLAT-600 er Tasks med hver sin PR. PLAT-601 får tre nye sub-tasks (ikke oprettet), som PLAT-607 fik
(§4.5.4), hver med sin PR ind i `integration/PLAT-596-hubspot-upload`. `nnn` i en branch er den nye sub-tasks nøgle.
Linjetallene er med tests og docs. Ingen slice ændrer `openapi.json`, medmindre René vælger BK4 b.

| # | Jira | Jira-titel | Branch | Indhold | Rører | Afhænger af | Ca. linjer |
| --- | --- | --- | --- | --- | --- | --- | --- |
| K1 | PLAT-543 | "Add Meetings module POST book slot + double-book guard" (guarden ligger i PLAT-601, §4.2) | `feat/PLAT-543-book-through-scheduler` | Bookingen over Scheduler. Setup-læsningen `GET …/meeting-links/book/{slug}`: præcis én længde, ellers warning og 502 som tiderne, og hvert påkrævet samtykke besvares `consented: true` (beslutning 9a). Formularfelter efter BK3. `POST …/meeting-links/book` med transportens 15 s og uden retry. 200 giver `booked` med `startsAt` plus længden, en 4xx med optaget-`subCategory` 409 `conflict` (**Målt 2026-10-27:** se [05 §1](05-double-booking-guard.md#hvad-hubspot-dokumenterer-om-book-kaldet)), anden 4xx 502, timeout, netværk eller 5xx 504 `not_confirmed`. `HubSpotException` får `SubCategory`, læst som `category` med eget formtjek. `HubSpotMeetingScheduler` holder op med at kalde stubben, som stadig svarer uden token eller slug. Ingen tabel, ingen guard | `Infrastructure/HubSpot/Scheduler/` (client, scheduler, startup, `Payloads/` til setup og book-body), `Infrastructure/HubSpot/HubSpotException.cs`, `HubSpotErrorCodes.cs`, tests (`UnitTests/HubSpot/Scheduler/HubSpotMeetingSchedulerTests.cs`, `HubSpotErrorCodesTests.cs`), `docs/api/modules/meetings.md`, docs-blokken i `bruno/Meetings/Book meeting.bru` | intet | 500-650 |
| K2 | ny under PLAT-601 | "Log every booking attempt in meeting_booking" | `feat/PLAT-nnn-booking-attempt-log` | Tabellen fra §4.3 med alle kolonner, status-check (D160), lease-check og indekserne `(email_key, created_at)` og `(expires_at)`, table comment, re-scaffold og deny note i `PolicylessTables`. `Meetings--EmailKeySecret` og nøglen. `MeetingsService` i Core: indsæt `pending` med lease, book, afgør til `booked`, `rejected`, `failed` eller `unknown` med `http_status` og `hubspot_category`. `IMeetingScheduler.BookAsync` returnerer udfaldet med HubSpots status og category i stedet for at kaste, og servicen kaster `AppException`. Sweep i insert-transaktionen som `AuthFlowRetention`. Endpointet kalder servicen. Ingen unikke indekser endnu, så ingen guard | `tools/FinoboPlatform.Migrator/Sql/Schema/` (ny migration), `Infrastructure/Persistence/PlatformDbContext.cs` og `Entities/` (scaffold), `Infrastructure/Persistence/Meetings/` (repository, retention), `Core/Modules/Meetings/` (service, `Interfaces/IMeetingBookingRepository.cs`, udfaldet, nøglen), `IMeetingScheduler.cs`, `StubMeetingScheduler.cs`, `HubSpotMeetingScheduler.cs`, `Api/Modules/Meetings/` (endpoint, startup, options), tests (`IntegrationTests/Persistence/PolicylessTables.cs`, ny `IntegrationTests/Persistence/Meetings/`, unit-test af servicen, `ContractTests/Architecture/VaultSecretNameTests.cs`, en Meetings-host med repository-double), `docs/api/modules/meetings.md`, `bicep/README.md` | K1 (portens form). Kædet på K1's branch, til den er merget | 600-700. Går den over, flytter sweepet til K3 |
| K3 | ny under PLAT-601 | "Refuse a second open booking for the same person or time" | `feat/PLAT-nnn-double-booking-guard` | En ny migration med de to partielle unikke indekser `where status in ('pending', 'unknown', 'booked')`. `insert … on conflict do nothing`, og en `23505` giver 409 `in_progress`. Konflikten afgøres som i 4.7.2, og hvert afvist forsøg får en `blocked`-række. Indtil K4 spærrer et kommende `booked` på en anden tid med 200 `already_booked` og et `unknown` med 409 `in_progress` (fail-closed). **Erstattet 2026-10-27:** overlap-reglen (se §6) | migration, `Infrastructure/Persistence/Meetings/` (repository), `Core/Modules/Meetings/` (service), tests (integration: (i)-(iv) fra [05](05-double-booking-guard.md#1-de-fire-tilfælde), et samtidigt dobbelt-insert og `elapsed`, plus unit), `docs/api/modules/meetings.md` | K2. Kædet | 400-500 |
| K4 | ny under PLAT-601 | "Look up a booking's meeting in HubSpot after a timeout and before blocking on it" | `feat/PLAT-nnn-meeting-lookup` | **Droppet 2026-10-27** (PLAT-684). Opslaget (v4 #8-#10) i `Infrastructure/HubSpot/Scheduler/`: `GET crm/objects/2026-03/contacts/{email}?idProperty=email`, associations til meetings og `POST crm/objects/2026-03/meetings/batch/read` (read-only, så det må gentages), ±60 s, én deadline på 3 s over hele kæden. En ny portmetode på `IMeetingScheduler` med to kaldere i servicen: recovery efter timeout eller 5xx (fundet giver `booked`, ellers `unknown` og 504) og aflysningstjekket ved konflikt (`CANCELED` eller "ikke fundet" efter BK2 giver `cancelled` på et `booked` og `failed` på et `unknown` og et nyt forsøg, ellers `blocked`). Regler efter BK1 og BK6 | `Infrastructure/HubSpot/Scheduler/` (client, payloads, scheduler), `Core/Modules/Meetings/` (port, service), `Infrastructure/Persistence/Meetings/` (marker `cancelled`), `StubMeetingScheduler.cs`, tests (client med `RecordingHttpHandler`, service, en integrationstest af `cancelled`), `docs/api/modules/meetings.md` | K3. Kædet | 550-650. BK1 c +50, BK6 b +100 og en migration |
| K5 | PLAT-600 | "Keep konverteringspunkt 'Diamant: Selvbook' after booking (v4 PR #129 parity)" | `feat/PLAT-600-selvbook-to-hubspot` | `RecordSelfBookingAsync(email)` på porten, `NullHubSpotUpload`, `RecordingHubSpotUpload` og `ServiceBusHubSpotUpload`. `SelfBookingWrite`: `leadtype__c = Diamant` og `konverteringspunkt__c = "Diamant: Selvbook"`, med `Diamant` flyttet ét sted hen sammen med `EconomicCheckWrite`. Kaldet i endpointet efter begge 200-udfald, som PLAT-610's kald (§4.4.1). `MeetingsModuleStartup` registrerer `NullHubSpotUpload` med `TryAdd`. Samtykke efter BK4 | `Core/HubSpotUpload/` (port, null), `HubSpotUpload/Writes/` (ny skrivning, `EconomicCheckWrite.cs`), `HubSpotUpload/ServiceBus/ServiceBusHubSpotUpload.cs`, `Api/Modules/Meetings/MeetingsEndpoints.cs`, `MeetingsModuleStartup.cs`, tests (unit-test af skrivningen, `ServiceBusHubSpotUploadTests`, `RecordingHubSpotUpload`, Meetings-kontrakttest), `docs/api/shared/hubspot-upload.md`, `docs/api/modules/meetings.md` | intet: stubbens 200 er allerede en kalder | 200-300 (intet linjegulv, §6 rutinebeslutninger 2026-10-16 nr. 2). Med BK4 b +100-150 og `openapi.json`, `generated/` og Bruno |

**Rækkefølge.** K1 og K5 kan starte nu og køre parallelt. K2 kædes på K1, K3 på K2 og K4 på K3, og hver kan bygges,
mens den forrige er i review, men de merges i rækkefølge. Den kritiske vej er K1, K2, K3 og K4. Ship-PR'et kræver alle
fem. PLAT-554 (PostHog) kommer efter K2-K4 (§4.2), og PLAT-611 (timeouts) står uændret: med K1 tager setup og booking højst 3 s plus 6 s (A10), men
køsendingen efter et 200 har sine egne 5 s, og recovery kommer oveni, mens webben giver op efter 10 s.

**Konflikter.**
- `MeetingsEndpoints.cs` og `MeetingsModuleStartup.cs`: K2 (endpointet kalder servicen) og K5 (endpointet køer
  Selvbook). Den, der merges sidst, merger integrationsbranchen ind og beholder begge sider (handoff §0f).
- Upload-portens filer (`IHubSpotUpload`, `NullHubSpotUpload`, `RecordingHubSpotUpload`, `ServiceBusHubSpotUpload`): K5 og
  enhver upload-slice, der kører samtidig (PLAT-620, PLAT-651, PLAT-652).
- `docs/api/modules/meetings.md`: alle fem. `HubSpotMeetingScheduler.cs`, `IMeetingScheduler.cs`, servicen og
  repositoryet: K1-K4, som er kædede.

**Renés side.** `Meetings--EmailKeySecret` lægges i dev- og staging-vaultet, før K2 testes på en preview (et
`az keyvault secret set`, som René kører). Live-testen af K1, K2 og K4 booker i hans kalender (BK5).

**Verificerbart pr. slice.**
- K1: unit-tests af book-body'en (slug, navn, e-mail, `startTime`, længden, `timezone`, samtykkerne) og af hvert udfald
  mod de fire fejlkoder. `git diff` på `openapi.json` er tom. Live efter BK5: én booking på en preview, mødet i
  sandboxen, og en booking af samme tid giver 409.
- K2: hvert forsøg giver én række med udfald, status og category og uden e-mail. Sweepet sletter kun udløbne rækker, og
  den nye tabel er nægtet alle andre roller end `service_role`.
- K3: (i) et dobbeltklik og to samtidige inserts giver ét møde, (ii) en tid, der ikke overlapper personens møde,
  bookes, (iii) en anden e-mail på samme tid stoppes ikke af guarden (rådgiverens tid er HubSpots at afvise), og (iv)
  et overlap med et `booked` på en anden start eller med et `unknown` giver 409 `conflict` (§6, 2026-10-30).
- K4: en timeout med et fundet møde giver 200 `booked`, et `CANCELED`-møde frigiver personen, og et gyldigt møde spærrer.
- K5: skrivningen er præcis de to nøgler. 200 giver én skrivning, alle fejl ingen. Sandbox-payloadtesten fra handoff §0c
  (opret og læs tilbage, ingen booking).

#### 4.7.4 Rutinevalg, som René kan vende

- **`MeetingsService` i `Core/Modules/Meetings/`** styrer guarden, som de andre moduler gør. HubSpot ligger bag
  `IMeetingScheduler` og Postgres bag `IMeetingBookingRepository` (regel 4).
- **Setup læses ved hver booking**, uden cache, som tiderne (§6, 2026-10-15, nr. 4).
- **Book-svarets body læses ikke.** Start og længde kendes allerede, og §4.3 gemmer intet HubSpot-id. **Ændret 2026-10-27 (BK9):** `start` og `end` læses fra svaret.
- **Book bruger transportens `TotalTimeout` på 15 s**, som er v4's tal, så der kommer ingen ny konstant. `POST` gentages
  aldrig.
- **En optaget tid kendes kun på `subCategory`.** v4 læste også beskedteksten (`hubspotSchedulerClient.ts:248-262`), men
  den kan gentage input, og transporten læser den aldrig. Giver HubSpot kun signalet i teksten, bliver en optaget tid en
  502 i stedet for en 409, hvilket BK5 kan vise. **Målt 2026-10-27:** se [05 §1](05-double-booking-guard.md#hvad-hubspot-dokumenterer-om-book-kaldet).
- **K1 beholder portens kastede fejl.** K2 lader `BookAsync` returnere udfaldet, fordi loggen er den første, der læser
  HubSpots status og category.
- **`expires_at` sættes ved udfaldet:** `booked` får `greatest(created_at + 30 dage, slutningen af mødedagen i
  Europe/Copenhagen)`, og alle andre `created_at + 30 dage`. Det læser beslutning 10 og §4.3's formel sammen. Formlen,
  som den står, ville også holde en afvist række for et fjernt møde ud over 30 dage.
- **Hele den godkendte tabel kommer i K2's migration.** K3's egen migration tilføjer `ends_at`, kræver den på `booked`
  i status-checket og tilføjer det partielle unikke indeks på `email_key` og indekset på `expires_at` (intet er i
  produktion).
- **Indekset `(meeting_slug, starts_at)` bliver** (**droppet 2026-10-27:** overlap-reglen har intet indeks på tiden, §6), fordi begge links er personlige: sandboxens `rbossen` er en
  PERSONAL_LINK (§5), og v4's `dsoerensen/selvbook-okonomitjek` er personlig ([05 §1](05-double-booking-guard.md#hvad-hubspot-dokumenterer-om-book-kaldet)).
  Bliver prod round robin, udgår det. **Erstattet af BK7 (2026-10-27):** intet indeks på tiden.
- **Opslaget går uden om search** (`idProperty=email`), så det deler ikke uploadens search-grænse, og Meetings-kaldene
  går ikke gennem `HubSpotCallBudget`, som er uploadens. Associations læses med `limit=50` uden paging, som v4
  (`hubspotMeetingLookup.ts:90`).
- **Selvbook sendes efter `booked` og `already_booked`**, fordi v4 også synkede efter `duplicate_success`
  (`procedures.ts:198-224`). Værdien er `Diamant: Selvbook` efter PLAT-600's acceptkriterium, og prod-workflowet
  `4677154037` "selvbook ekskluderet" læser netop den tekst (`docs/hubspotSync/workflow-dependencies.md:139`).
- **Ingen `keepSelvbookKonverteringspunkt`** (§4.2, række 8): bookingen ligger sidst i flowet. Kører webben en ny
  beregning efter en booking, skriver `CalculationWrite` `Platform_Onboarding` hen over Selvbook (beslutning 7a).
- **K5 starter nu**, fordi stubbens 200 allerede er en kalder. Indtil K1 er merget, får en sandbox-kontakt Selvbook uden
  et møde, hvilket er harmløst i sandboxen.
- **Sub-tasks under PLAT-601 uden egen feature-branch**, hver med sin PR ind i integrationsbranchen og kædet, som PLAT-607.
- **En manglende `Meetings--EmailKeySecret`** fejler lukket ved booking, som de andre `Unconfigured*`-klienter, og aldrig
  ved opstart, fordi `dotnet build` starter hosten uden hemmeligheder.

### 4.8 PLAT-651 arbejdsordre (2026-10-21)

> Dybdegennemgangen af husstandsmodulet (René 2026-10-21) står i [06](06-husstand-gennemgang.md), med rettelser til denne sektion i dens §4.2 og spørgsmålene HD1-HD6 i dens §7. Den går forud for alt herunder.

Til Renés go, og ingen implementer starter før det. PLAT-651 (Task under PLAT-596, ikke en prod-blokker, René 2026-10-20) sender det, der
blev S4 og S5 i PLAT-607: husstand, løn, faste udgifter, bank, formål og forbrugsgæld
([01 §3.1](01-v4-hubspot-upload.md#31-contact-initial-lead-submitinitiallead--submitinitialleadmulti)). .NET-stierne udelader
`apps/api/src/FinoboPlatform.`, og v4-stierne er i v4-repoet på ddb4a337. Husstanden (PLAT-249, #428) ligger i integration siden synkroniseringen
`dbeca958`. Sandboxen er læst 2026-10-21 (portal `149544227`, `accountType: SANDBOX`, kun læsning): alle 39 properties findes, og de
tre select-felter har de options, som tabellen nævner.

#### 4.8.1 Property-map

Fælles regler er som i §4.5.3: kun nøgler med en værdi (`ContactProperties.Set`), tal med invariant kultur og 0 udeladt, og en ukendt option giver 400, som
dead-letterer hele skrivningen. v4 sendte alt i ét kald, `submitInitialLeadMulti.ts:252-257`.

| Property | Sandbox | v4 (værdi) | Kilde i API'et i dag | Status |
| --- | --- | --- | --- | --- |
| `beregner_personer_i_husstanden` | select `1`, `2` | `mapOnboardingToContactProperties.ts:49-52`, antal voksne som tekst | `HouseholdSnapshot.Adults.Count` (`Core/Modules/Household/HouseholdSnapshot.cs:6`). Højst 2 (`HouseholdFieldRules`) | **kilde** |
| `beregner_personer_i_husstanden_born` | select `0`-`10` | `:55-62`, antal børn som tekst, v4 udelod 10 | `HouseholdSnapshot.Children` uden `IsEighteenOrAbove` (`HouseholdPersonSnapshot.cs:30`). Højst 10 (`HouseholdFieldRules.cs:14`), og sandboxen har 10 | **kilde** |
| `beregner_voksen_1_lon_for_skat`, `beregner_voksen_2_lon_for_skat` | number | `:68-81` og `:113-116`, brutto pr. måned over 0, voksen 2 kun med to voksne | `HouseholdPersonSnapshot.Economy.GrossIncomeMonthly` (`Core/Modules/Person/CurrentIncome.cs`). Voksen 1 er `IsSelf` | **kilde** |
| `beregner_voksen_1_lon_efter_skat`, `beregner_voksen_2_lon_efter_skat` | number | `:117`, `estimateNetMonthlySalary(brutto)` (`shared/estimateNetMonthlySalary.ts`, 2026-skat) | `Economy.NetIncomeMonthly`, som kunden selv har skrevet (`EconomyWrite.cs`, aldrig over brutto). Intet skal porteres, hvis den gemte værdi dur (H3) | **kilde** (H3) |
| `beregner_indbetaler_til_faste_udgifter` | number | `:83-90`, faste udgifter pr. måned over 0 | **ingen**. Ingen kolonne, request eller response | **ingen kilde** |
| `beregner_voksen_1_nuvaerende_bank` | select, 79 options (52 synlige). Label `SJF Bank` har værdien `Sparekassen Sjælland-Fyn` | `:92-95`, option-værdien | **ingen**. `LoanInput` har ingen långiver | **ingen kilde** |
| `beregner_formaal_med_forloebet` | tekst (textarea), ingen options | `:25-37` og `:97-102`, v4-label, eventuelt `" - <fri tekst>"` på højst 120 tegn. Labels: `shared/onboardingProfile.ts:36-44` | `platform.goal` (`Infrastructure/Persistence/Entities/Goal.cs`), fra `goals` på `POST /onboarding/create-account` (`CreateAccountRequest.cs:31`, `GoalInput.cs:10-20`). Syv `kind`, v4 har seks labels (H4) | **kilde**, mapping åben (H4) |
| `beregner_{billan,su_lan,forbrugslan,tillaegslan,skattegaeld}_{1,2}_{storrelse,rente,ydelse__pr_mdr_}` | number | `mapConsumerDebtToContactProperties.ts:10-16,28-53`: `car_loan`, `student_loan`, `consumer_loan`, `family_loan`, `tax_debt`, højst to pr. type. Størrelse og ydelse afrundet og over 0, rente fra 0 og kun med en størrelse. De fire andre typer (`credit_line`, `credit_card_debt`, `installment_purchase`, `other_debt`) har intet felt og springes over | **ingen**. `LoanInput.Category` tillader kun `realkredit` og `banklaan` (`LoanInput.cs:24`, `Core/Modules/Loans/LoanCategories.cs`), og `platform.loan` kender ikke andre | **ingen kilde** |

Uden kilde: faste udgifter, bank og forbrugsgæld (de 30 felter). Alle er brugerens egne svar, som API'et hverken spørger om eller gemmer (H2).

#### 4.8.2 Tidspunktet

| Endpoint | Husstand | E-mail | Marketing-samtykke | Evidens |
| --- | --- | --- | --- | --- |
| `POST /household/link`, `POST /household/unlink`, `PATCH /person/{id}` | **ja**. Alle tre svarer med `HouseholdSnapshot`, så data er allerede i hånden | **ja**. Kalderens egen række i snapshottet har `Email` (`IsSelf`) | **ja, serverside**. `PersonService.ListConsentsAsync` (`Core/Modules/Person/PersonService.cs:35`) giver seneste afgørelse pr. type | `Api/Modules/Household/HouseholdEndpoints.cs:66-94`, `Api/Modules/Person/PersonEndpoints.cs:96-108`. Alle er `RequireAuth` |
| `POST /onboarding/create-account` | **nej**. Opretter altid én voksen og ingen børn (`OnboardingService.cs:61`) | ja (`contact.email`) | ja (`contact.consents`, browserens egne flueben) | har `goals`, men ingen husstand, løn, bank eller gæld |
| `POST /calculators/refinancing/public` | nej | ja | ja, som #539 | rammen v4 brugte, men intet i requesten |
| `GET /household` | ja | ja | nej, en læsning | sender intet |

Husstanden findes kun bag login, og ingen pre-konto-rute bærer den. v4 sendte den i leadet, fordi profilen lå i browseren. Her skal skrivningen derfor følge
husstandens egne skrivninger. Samtykket læses i databasen og ikke fra browseren, og en kunde, der tilbagekalder det, stopper skrivningerne uden kontraktændring.
`MarketingConsentGate` tager i dag kun requestens `consents` (`Api/HubSpot/MarketingConsentGate.cs:10`), så slice 1 får en variant, der spørger personens egne samtykker.

Formålet kan følge `create-account` (`goals` og samtykket ligger i requesten, ingen kontraktændring) eller `confirm-account` (H6). Faste udgifter, bank og forbrugsgæld har **intet
nuværende tidspunkt**, fordi ingen rute bærer dem. Mulighederne er i H2.

**Kontraktændring:** nej for slice 1 og 2. Ingen request eller response ændres, så `openapi.json`, `generated/` og Bruno er uændrede, og
der er ingen frontend-sub-task. Webben skal dog kalde husstands-endpointsene i onboarding, og det står allerede i PLAT-651's beskrivelse. For slice 3 afhænger det af H2: et nyt
felt på en request er en kontraktændring og får en frontend-sub-task (`apps/web` rører vi aldrig).

#### 4.8.3 Slices

Sub-tasks under PLAT-651, hver med sin PR ind i `integration/PLAT-596-hubspot-upload`. Sub-task-numrene sættes ved oprettelsen, og alle sub-tasks er **foreslået**.
Linjetallene er med tests og docs. Slice 1 og 2 kan bygges nu, slice 3 venter på H2.

| # | Jira | Jira-titel | Branch | Indhold | Rører | Afhænger af | Ca. linjer |
| --- | --- | --- | --- | --- | --- | --- | --- |
| S1 | foreslået | "Queue the household for HubSpot when it changes" | `feat/PLAT-<n>-household-to-hubspot` | Porten får `RecordHouseholdAsync`, og `HouseholdSubmission` (e-mail, voksne med løn, antal børn under 18) bygges af snapshottet. Skrivningen `HouseholdWrite` giver de fem løn- og antalsfelter. Samtykke-varianten spørger personens samtykker. Kaldet sidder i link, unlink og `PATCH /person/{id}`. `FormatWhenPositive` og `Format` flyttes fra `CalculationWrite` til en fælles hjælper. Sandbox-payloadtest og preview med Bruno før merge | `Core/HubSpotUpload/` (port, `NullHubSpotUpload`, `HouseholdSubmission.cs`), `HubSpotUpload/Writes/` (`HouseholdWrite.cs`, `ContactPropertyNames`, `CalculationWrite`), `ServiceBus/ServiceBusHubSpotUpload.cs`, `Api/HubSpot/`, `HouseholdEndpoints.cs`, `PersonEndpoints.cs`, de to modulers startup (`TryAdd` af `NullHubSpotUpload`), `tests/` (enhed, kontrakt med `RecordingHubSpotUpload` i `HouseholdApiHost` og `PersonApiHost`), `docs/api/shared/hubspot-upload.md`, `docs/api/modules/household.md` | intet, men se konflikterne nedenfor | 500-650 |
| S2 | foreslået | "Queue the purpose for HubSpot with the account" | `feat/PLAT-<n>-purpose-to-hubspot` | `RecordPurposeAsync(email, goals)` på porten og `PurposeWrite` med mappingen fra H4. `CreateAccountAsync` i endpointet køer den bag `MarketingConsentGate` på `contact.consents`. Fri tekst højst 120 tegn | port, `NullHubSpotUpload`, `ServiceBusHubSpotUpload`, `ContactPropertyNames`, `OnboardingEndpoints.cs`, `tests/`, `hubspot-upload.md` | S1 for porten og samtykke-hjælperen (H4 og H6 først) | 300-380 |
| S3 | foreslået, **venter på H2** | "Queue consumer debt, bank and fixed expenses for HubSpot" | `feat/PLAT-<n>-debt-bank-to-hubspot` | Afhænger af H2. Med a: valgfrie felter på den request, som vælges, de 30 forbrugsgælds-felter, `beregner_indbetaler_til_faste_udgifter` og banken som validerede option-værdier. Kontraktændring og en frontend-sub-task | request, `CalculationSubmission` og `CalculationWrite` (hvis public-beregningen vælges), `ContactPropertyNames`, `openapi.json`, `generated/`, Bruno, `tests/`, docs | H2, S1 | 450-650. Over 700 deles i forbrugsgæld (ca. 400) og bank med udgifter (ca. 300) |

**Konflikter med parallelle slices.** S1 og S2 rører `ContactPropertyNames`, porten, `NullHubSpotUpload`, `RecordingHubSpotUpload` og `ServiceBusHubSpotUpload`, som også
booking (PLAT-543, PLAT-600) og PLAT-620 kan røre. S1 rører `CalculationWrite` kun ved at flytte de to talhjælpere, så en parallel PLAT-607-rettelse
konflikter på få linjer. S3 rører `CalculationSubmission` og `CalculationWrite` kun med H2 a på den offentlige beregning. Den, der merges som nummer to, merger integration ind
(merge commit, aldrig rebase), beholder begge sider og gør de delte hjælpere byte-identiske.

**Verificerbart.** Unit: `HouseholdWrite` giver præcis tabellens nøgler, 0 udelades, voksen 2 kun med to voksne, og hver select-værdi er blandt de målte options. Kontrakttest: givet
marketing-samtykke i databasen giver link, unlink og patch én skrivning med kalderens e-mail, uden samtykke ingen, og svaret er uændret i begge tilfælde. Live: sandbox-payloadtest, derefter preview med Bruno.

Rutinevalg, som René kan vende:

- **Skrivningen bygges af snapshottet, som endpointet allerede har**, så S1 ikke tilføjer en læsning. Kun samtykket er en ny læsning.
- **Voksen 1 er `IsSelf`**, voksen 2 den anden voksne. **Børn** er rækker i `Children` uden `IsEighteenOrAbove`, og en barnerække uden fødselsdato tæller med. Egenskabens label siger "under 18".
- **Løn** skrives pr. voksen, når tallet er over 0, brutto og netto hver for sig. v4 skrev netto, så snart brutto var over 0.
- **Antal voksne og børn sendes fra den faktiske husstand**, også når den kun er standardhusstanden (én voksen, ingen børn) og kunden kun har rettet sin løn.
- **`leave` og `invite/accept` sender ikke**, fordi ingen af dem returnerer snapshottet. Husstanden i HubSpot rettes ved næste link, unlink eller patch.
- **Forbrugsgældens fire typer uden felt** springes over som i v4, og et tredje lån af samme type udelades.
- **Ingen nye tabeller** i S1 og S2. En tabel til faste udgifter, bank eller gæld kræver Renés godkendelse (H2 b).

### 4.9 PLAT-652 arbejdsordre (2026-10-21)

Til Renés go, og ingen implementer starter før det. Telefonskiftet fra profilen (PLAT-479) er ikke i `staging` eller
integrationsbranchen endnu: ship-PR #551 (`integration/PLAT-479-phone-change`) er åben. Stierne nedenfor er læst på
den branch og udelader `apps/api/src/FinoboPlatform.`. Kun PLAT-652 er skrevet her, og kun backend.

#### 4.9.1 Øjeblikket og skrivningen

- **Trigger:** `POST /auth/phone/confirm`, `AuthEndpoints.ConfirmPhoneChangeAsync` (`Api/Modules/Auth/AuthEndpoints.cs:306-321`,
  mappet i linje 96). Det er svaret 204 efter `PhoneChange.ConfirmAsync` (`Core/Modules/Auth/PhoneChange.cs`), dvs. efter
  koden er indløst, og `phone` og `phone_confirmed_at` er skrevet i samme transaktion. Hverken start (`PATCH /auth/phone`)
  eller en fejlet kode sender noget.
- **Skrivningen:** den eksisterende `IHubSpotUpload.RecordVerifiedPhoneAsync(email, phone)` (`Core/HubSpotUpload/Interfaces/IHubSpotUpload.cs:13`,
  `VerifiedPhoneWrite.From`). Ingen ny skrivetype, ingen ny portmetode, handleren er uændret. Den sender `phone` (`+45 12 34 56 78`)
  og `konverteringspunkt__c = Platform_Onboarding`, intet andet (se T2 om det sidste).
- **Data efter bekræftelsen:** `ConfirmAsync` giver intet tilbage, og nummeret ligger kun i den indløste flow-række. Endpointet
  læser personen igen med `IPersonContactLookup.FindContactAsync` (allerede brugt af `PhoneChange`): `Email` og det nu
  bekræftede `Phone` (E.164). Er `Email` null, eller er der ingen række, sker der intet. `PhoneChange` og dens signatur ændres ikke.
- **Samtykke:** profilruten har intet i requesten (`flowId` og `code`), men personen er logget ind, og
  `PersonService.ListConsentsAsync` giver den gemte tilstand pr. type (`ConsentDecision.Granted`, aldrig besluttet = ikke givet).
  Med T1 a læser `marketing_information` dér og sender kun ved `granted`. `MarketingConsentGate.WriteAsync` tager i dag
  `IReadOnlyList<ContactConsentInput>`, så den får en overload på en `bool`, som den eksisterende kalder videre til
  (ca. 10 linjer, de andre kaldere uændrede).
- **Kontrakt: ingen.** Svaret er stadig 204 og requesten uændret, så `openapi.json`, `packages/api-contracts/generated/` og Bruno
  er uændrede, og der skal ingen frontend-sub-task til. Webben kalder ikke endpointet endnu (`docs/platform-flows.md`, "Ingen endnu").
  Skriver uploaden fejl, kaster den ikke (portens kontrakt), så 204 afhænger ikke af HubSpot.
- **Eksisterende kontakt:** handleren søger på e-mail (`ContactWriteHandler`, `Search`) og opdaterer `phone` på fundet, ellers opretter den.
  Der er intet gemt HubSpot-id. Er personens e-mail en anden end kontaktens, giver søgningen et miss (en søgning på e-mail finder også
  sekundære adresser), og skrivningen opretter en ny kontakt med kun `phone`, `konverteringspunkt__c` og `lifecyclestage = subscriber`
  (T3).

#### 4.9.2 Slice

| # | Jira | Branch | Indhold | Filer | Afhænger af | Ca. linjer |
| --- | --- | --- | --- | --- | --- | --- |
| S1 | PLAT-652 "Queue a confirmed profile phone change for HubSpot" | `feat/PLAT-652-phone-change-to-hubspot` | `ConfirmPhoneChangeAsync` læser personens kontakt og gemte `marketing_information` og køer `RecordVerifiedPhoneAsync` bag gaten, derefter 204. `MarketingConsentGate` får en `bool`-overload. `AuthModuleStartup` registrerer `NullHubSpotUpload` med `TryAdd`, som `OtpModuleStartup` gør, så en host uden upload stadig kan løse porten | `Api/Modules/Auth/AuthEndpoints.cs`, `AuthModuleStartup.cs`, `Api/HubSpot/MarketingConsentGate.cs`, tests (`AuthEndpointTests` eller phone-change-testen, `RecordingHubSpotUpload`), `docs/api/modules/auth.md` (afsnittet "The phone change"), `docs/api/shared/hubspot-upload.md` (diagram og afsnittet om samtykke), `docs/platform-flows.md` kun hvis rækken om telefonskift skal pege på HubSpot | #551 merget i `staging` og staging synket ind i `integration/PLAT-596-hubspot-upload`. Branchen tages fra integration efter synket | 150-200 |

Verificerbart: kontrakttest på tre veje. Gemt `marketing_information` giver én skrivning med personens e-mail og det nye E.164-nummer. Afslået eller aldrig besluttet giver ingen, og ingen e-mail giver ingen. 204 i alle tilfælde, og en forkert kode giver 400 uden skrivning.
`git diff` på `openapi.json` er tom. `dotnet build`, `dotnet test` og `dotnet format --verify-no-changes` er grønne.
Sandbox-test før merge: en bekræftet ændring på en preview (egen kø, PLAT-653) giver en sandbox-kontakt med det nye `phone`.
Bruno bruges, fordi webben ikke kalder endpointet: `PATCH /auth/phone`, derefter `POST /auth/phone/confirm`.

Rutinevalg, som René kan vende:

- **Kaldet ligger i endpointet**, som ved `POST /otp/verify` (`OtpEndpoints.cs:67-69`), ikke i `PhoneChange`: gaten og samtykkereglen ligger i `Api`, og `Core` forbliver uden ny afhængighed.
- **Personen læses igen efter bekræftelsen** i stedet for at lade `ConfirmAsync` returnere nummeret. Intet i `PhoneChange` ændres. Vil René have det anderledes, er det én `Task<string>`.
- **Ingen ny skrivning, ingen `mobilephone`**, samme nøgler som onboardingens telefon (§4.4.1).
- **Intet gemt HubSpot-id** og ingen update-only-flag (§4.4.2 a blev fravalgt). Et e-mail-miss accepteres jf. T3.
- **Én slice**: ingen kontraktændring, og kodedelen er under grænsen på ca. 700 linjer.

### 4.10 PLAT-672 arbejdsordre: rådgiveren i bookingsvaret (2026-10-23)

Til Renés go. Resultatsiden skal kunne sige "Du har booket møde med …" og vise rådgiverens billede. Begge slices
rører K1's filer, så de tages fra integrationsbranchen, når #559 er merget. Stierne udelader
`apps/api/src/FinoboPlatform.`. Svarene A1-A5 står i §6.

#### 4.10.1 Kaldene

- **Mødet:** efter `book` læses `GET crm/objects/2026-03/meetings/{calendarEventId}?idProperty=hs_unique_id&properties=hubspot_owner_id`,
  med id'et escaped helt (det indeholder `=`, `-` og `_`). Et direkte opslag, ikke en søgning: `hs_unique_id` har
  `hasUniqueValue: true`, og bookingsvarets `calendarEventId` er mødets `hs_unique_id` (begge målt 2026-10-23, stien svarer 200).
  Bookingsvaret har intet owner-felt.
- **Rådgiveren:** `GET crm/owners/2026-03/{hubspot_owner_id}` giver `firstName`, `lastName` og `email` (målt 200). Caches i
  hukommelsen pr. owner-id (én replika er accepteret). Setup'ens medlemsliste bruges ikke: den er nøglet på `userId`, og på
  prod er owner-id ikke `userId` for 2 af 54 owners (målt 2026-10-23).
- **Billedet (S2):** `GET users/{email}/photos/96x96/$value` i workforce-tenanten, over `Microsoft.Graph` med
  `PlatformAzureCredential.ForHost` (managed identity i Azure, `az login` lokalt, D151). Rettighed: `ProfilePhoto.Read.All`
  (application), Microsofts mindste for et brugerfoto. 404 er intet billede, altså `photo: null`. Caches pr. e-mail.
  Svaret er en data-URI, `data:image/jpeg;base64,…` (A1).
- **Kaldtal pr. booking:** ét HubSpot-kald mere end i dag, plus owner-kaldet første gang en rådgiver får en booking. Graph: intet
  ved cache-hit.
- **Fejl:** når opslagene kører, er mødet booket. Fejler et (HubSpot, Graph eller deadline), svarer endpointet stadig 200 `booked`
  med `advisor: null` (S1) eller `photo: null` (S2) og logger en advarsel uden identifikatorer.
- **Kontrakt:** `BookMeetingResponse` får `advisor`, `{ firstName, lastName, email }` i S1 og `photo` i S2, eller `null`. Webben
  (resultatsiden) er PLAT-674 "Web: show the booked advisor on the result page".
  PLAT-750 har erstattet det med `consultant: { firstName, photo }`; `photo` er `null`, indtil PLAT-728's Graph-slice fylder det.
- **`already_booked`:** K2's `meeting_booking` får en kolonne til owner-id (A5), så svaret kan bære rådgiveren uden mødeopslag.
  Tabellen skal stadig godkendes (§4.3).
- **Før S2:** hvert miljøs managed identity skal have app-rollen `ProfilePhoto.Read.All` på Microsoft Graph i workforce-tenanten,
  tildelt af en admin. Om det kan ligge i Bicep, afhænger af deploy-identitetens rettigheder (ikke undersøgt). Ellers er det et
  `az rest`-kald pr. miljø, som René kører.

#### 4.10.2 Slices

| # | Jira | Branch | Indhold | Filer | Afhænger af | Ca. linjer |
| --- | --- | --- | --- | --- | --- | --- |
| S1 | PLAT-672 "Return the booked advisor with the meeting" | `feat/PLAT-672-booked-advisor` | Møde- og owner-opslaget med cache efter `book`, `advisor` i `MeetingBooking` og i svaret, fejl giver `advisor: null` | `Infrastructure/HubSpot/Scheduler/` (client, payloads, scheduler), `Core/Modules/Meetings/MeetingBooking.cs` og en ny `MeetingAdvisor.cs`, `Api/Modules/Meetings/Responses/`, `MeetingsEndpoints.cs`, `StubMeetingScheduler.cs`, tests (`HubSpotMeetingSchedulerTests`, kontrakttesten), `openapi.json`, `packages/api-contracts/generated/`, `apps/api/bruno/Meetings/Book meeting.bru`, `docs/api/modules/meetings.md` | #559 merget | 300-400 |
| S2 | PLAT-673 "Add the advisor's Entra photo to the booking answer" | `feat/PLAT-673-advisor-photo` | Graph-klienten i workforce-tenanten, foto-cachen, `photo` i svaret | en port i `Core/Modules/Meetings/Interfaces/`, klienten i `Infrastructure/Identity/`, DI, tests, `openapi.json`, `generated/`, Bruno, `docs/api/modules/meetings.md`, `docs/api/shared/entra.md` | S1 merget, app-rollen tildelt i dev | 250-350 |

Verificerbart: S1 har unit-tests for fundet owner (rådgiveren i svaret), fejlet mødeopslag (200 og `advisor: null`) og
cache-hit (ét owner-kald for to bookinger). En booking på previewen viser rådgiverens navn. S2: en booking på previewen giver en
data-URI, og en rådgiver uden billede giver `photo: null`.

Rutinevalg, som René kan vende:

- **Én deadline på 3 s over opslagene**, som K4's, så bookingen ikke kommer tættere på webbens 10 s end nødvendigt.
- **Stubben svarer `advisor: null`.** En fast stub-rådgiver ville hjælpe webben lokalt, men har ingen anden kalder.
- **96x96 og 24 timers cache** for både owners og billeder.
- **To slices**, så S1 ikke venter på app-rollen.

## 5. Sandbox-forudsætninger

**Status 2026-10-14.** Den nuværende sandbox er portal `149544227`, en kopi af prod oprettet 2026-10-14 (erstatter den tidligere
sandbox). Konto: `Europe/Copenhagen`, `DKK`.

- **Properties:** 158 af v4's 178 contact-properties findes. De 20 loan slot 4- og 5-properties mangler, og det er ukendt,
  om prod har dem. Kun PLAT-607 berøres. `hs_marketable_status` er read-only, men en skrivning afvises ikke: HubSpot ignorerer den (målt 2026-10-15, beslutning 12).
- **Records:** 0 contacts og 0 deals.
- **Workflows:** 19, alle deaktiverede. En testkontakt udløser ingen mail eller SMS, og der oprettes ingen deals.
- **MCP-nøgle:** `HUBSPOT_SANDBOX_SERVICE_KEY` i `.devcontainer/.env.mcp`, som René kalder "staging keyen". Den har
  `crm.objects.contacts.read/write`, `crm.schemas.contacts.write`, `scheduler.meetings.meeting-link.read`, `automation` og
  `analytics.behavioral_events.send`. Den mangler stadig `behavioral_events.event_definitions.read_write`, så
  calculator-event-definitionen er ikke tjekket.
- **Meeting link:** slug `rbossen`, PERSONAL_LINK, Office 365-kalender forbundet, man-fre 09-17, 15 min buffer, ingen
  påkrævede formularfelter, `legalConsentEnabled: false`. Det tilbød 15/30/60 min, og René trimmede det til én længde 2026-10-16 (PLAT-602). Spejling af prod's samtykkebokse, hvis prod har nogen, er ikke bekræftet.

| Krav | Status |
| --- | --- |
| `crm.objects.contacts.write` (upload og booking), `crm.schemas.contacts.write` (agenter opretter manglende properties), `analytics.behavioral_events.send` (custom event) og tidszone `Europe/Copenhagen` i stedet for `US/Eastern` | gjort 2026-10-14 |
| Meeting link med forbundet kalender | gjort 2026-10-14 (slug `rbossen`). René trimmede linket `rbossen` til én længde 2026-10-16 (PLAT-602) |
| API'ets egen sandbox-nøgle som `HubSpot--AccessToken` i dev-vaultet og staging-vaultet (local, dev, previews og beta skriver alle til sandboxen). Prod får sin egen nøgle senere. Kræves, når PLAT-605 testes live | gjort 2026-10-14: service key i sandboxen, lagt i dev- og staging-vaultet. Om `oauth` kunne vælges, er ikke bekræftet |

**API'ets nøgle**, adskilt fra MCP-nøglen (§6, spm. 7). Mindste sæt:

| Scope | Dækker | Verificeret |
| --- | --- | --- |
| `crm.objects.contacts.read` | search, `GET` contact med `idProperty=email`, `GET` og batch read af meetings | ja, Required Scopes |
| `crm.objects.contacts.write` | create og PATCH af contacts. `POST …/meeting-links/book` accepterer ét af 24 write-scopes, herunder dette | ja |
| `scheduler.meetings.meeting-link.read` | `GET …/availability-page/{slug}` og `GET …/meeting-links/book/{slug}` | ja |
| `analytics.behavioral_events.send` | `/events/2026-03/send` (beslutning 12), kræver Professional | ja |
| `crm.objects.owners.read` | `GET crm/owners/2026-03/{id}`, rådgiveren i bookingsvaret (PLAT-672, §4.10). Mangler den, svarer hver booking `advisor: null` | MCP-nøglen læser owners (2026-10-23). API-nøglens scopes er ikke læst |
| `oauth` | `/account-info/2026-03/details` til portalvagten | referencen kræver det. Om en service key får det uden særskilt tildeling, er uverificeret |
| (som `crm.objects.contacts.read`) | `GET /crm/v4/objects/contacts/{id}/associations/meetings` | **uverificeret** |

API'et skal ikke have `crm.schemas.*.write` eller `behavioral_events.event_definitions.read_write`. Prod-nøglen får
samme sæt, når prod sættes op (§6, spm. 8).

**Meeting link.** Ikke en rigtig rådgivers kalender: v4's `dsoerensen/selvbook-okonomitjek` er personlig
([01, spm. 2](01-v4-hubspot-upload.md#åbne-spørgsmål)). Slug'en (`rbossen`) lægges i `HubSpot:MeetingSlug`, det eneste påkrævede
formularfelt må være `mobilephone`, og påkrævede samtykker læses ved runtime (beslutning 9). René oplyser, om linket
er personligt eller round robin, fordi det afgør indekset på tiden (§4.3).

**Properties og event.** Property-navne er uforanderlige, så manglende oprettes med prod-navnet efter en
sammenligning via `hubspot-list-properties`, og målingen skrives i `docs/hubspotSync/` (hubspot-skill). Eventnavnet
(`pe<portalId>_…`, i prod `pe310519663_calculator_form_submit`) er portal-specifikt, så sandboxen får sin egen event-definition. Navnet er en konfigurationsværdi pr. miljø i PLAT-605 og må aldrig hardcodes. Ved fuld payload skal option-**værdierne** matche ([01 §3.1](01-v4-hubspot-upload.md#31-contact-initial-lead-submitinitiallead--submitinitialleadmulti)).

**Workflows.** DoD kræver en kontakt og et møde, ingen deal. Kopierede workflows ankommer med `isEnabled: false`
(hubspot-skill §6). Slå aldrig sGTM- eller PostHog-workflowene (Guld, Diamant, Selvbook) til i sandboxen: de sender
konverteringer uden miljø-property ([01 §7](01-v4-hubspot-upload.md#7-miljøer-og-test-trafik)).

## 6. Åbne spørgsmål

### Nye spørgsmål fra arbejdsordren (beslutningskolonnen er tom med vilje)

| # | Spørgsmål | Evidens | Muligheder | Beslutning |
| --- | --- | --- | --- | --- |
| N1 | Hvor sendes initial lead før OTP? | Beslutning 3. Kontakttrinnet kalder intet API (`use-contact-step-form.ts:47-57`), og `POST /otp/send` bærer kun telefonen. v4's 3a havde rate limit 5/min/IP og Turnstile ([01 §4](01-v4-hubspot-upload.md#4-dedup-og-identitet)) | **a** nyt offentligt `POST /onboarding/lead` på 3a: v4's tidspunkt, men en ny overflade uden proof, der skriver i CRM'et og skal rate-limites. **b** valgfri `lead` på `POST /otp/send` (3b): før OTP, et trin senere end v4, ingen ny overflade. **c** initial lead og telefon begge ved `POST /otp/verify`: ingen kontraktændring, men lead'et opstår først efter OTP, mod beslutning 3 | "Leadet skal bare oprettes i HubSpot under Contacts, som laaneberegneren gør det." **Afgjort 2026-10-14:** tolket som **a**: v4's tidspunkt, initial lead på trin 3a før OTP via et nyt offentligt endpoint med rate limit som v4. **Bekræftet af René 2026-10-14:** "go with a for now, since it has to match v4". **Turnstile, 2026-10-14:** "Lets just start with rate limit only, then we'll add Turnstile once it works, and we have the onboarding working". Kun rate limit nu. Turnstile er en senere opgave, der ændrer kontrakten for `POST /onboarding/lead`. |
| N2 | Hvordan håndhæves "Du skal ikke kunne blive selvbook uden at have givet samtykke til økonomitjek" (spm. 3)? | Resultatsiden viser booking-kortet ved både Ja og Nej (`ResultScreen.tsx:68`). Economic-check gemmer intet (`OnboardingService.cs:111-128`). Med 6a autoriserer e-mailen i body'en alene en booking, og v4 tjekkede kun i klienten ([01, spm. 4](01-v4-hubspot-upload.md#åbne-spørgsmål)) | **a** kun i UI'et hos frontend-udvikleren, som v4. **b** booking kræver `.RequirePhoneVerifiedProof()`, og economic-check registrerer Ja: ændrer 6a og kræver tilstand. **c** Ja registreres pr. `email_key` og tjekkes af guarden: 6a står, men det er ny tilstand (kolonne eller tabel kræver Renés godkendelse) | "Når de siger ja tak til at booke tid, tages det som samtykke til selvbook, da de selv vælger tiden osv." **Afgjort 2026-10-14:** **a**, ingen serverside-tjek. Valget af tid er samtykket. **Ændret 2026-10-26 (PLAT-697):** booking tjekker nu marketing-samtykket og proof'en på serveren (se 9 og 6). |
| N3 | Hvem må læse dead-letter-køen? | Peek og replay kræver Data Receiver eller Data Owner, som ingen menneskegruppe har i dag, og beskederne bærer PII ([04 §3.4](04-levering-service-bus.md#34-dead-letter-køen)) | **a** Platform Developers får Data Receiver i dev og staging, prod senere. **b** ingen menneskeadgang: alarm, Sentry og purge efter 30 dage. **c** som a plus Data Owner til replay via Explorer | Udviklerne læser selv dead-letter-køen til at begynde med. **Afgjort 2026-10-14:** **a**, udviklernes sikkerhedsgruppe får Azure Service Bus Data Receiver i dev og staging. Prod-scope følger, når prod bygges. |

### Besvaret af René 2026-10-14 (svaret ordret efter pilen, min kommentar i kursiv)

1. Portal-id → 149544227 (ny sandbox, kopi af prod, 2026-10-14).
2. Nej på trin 4 → Tænker economic-check skal tage en bool ind som er accept eller decline, og så post det. Tænker det
   giver samme resultat? *Ja, som v4's `updateLeadWithNej`, men body'en skal også bære e-mailen, fordi proof'en kun
   har telefonen, og economic-check kommer før `create-account` (slice 3 og 5).*
3. Nej-bruger, der booker → Du skal ikke kunne blive selvbook uden at have givet samtykke til økonomitjek. *Se N2.*
4. PLAT-543 og PLAT-601 → Se svar på spørgsmålet. *Én tabel, slice 7b.*
5. Lead med beregningsfelter → Den er udenfor. Det kommer i takt med calculator-engine. *Slice 9.*
6. Booking-UI → Vi bygger udelukkende endpoints og backend. Alt UI og frontend står vores frontend udvikler for. *PLAT-546.*
7. Sandbox-nøgler → De skal have hver deres. Jeg skal vide præcis hvilke rettigheder API'et skal have når vi kommer
   så langt. Så får jeg lavet en Service Key til den. *Listen står i §5.*
8. Prod-nøglen → Senere, når vi kommer til at opsætte prod.

### Besvaret af René 2026-10-14, efter reviewet af slice 1-3

1. Bookingens "i gang" og "ikke bekræftet" → egne fejlkoder `in_progress` (409) og `not_confirmed` (504), som bygget i PR #476.
2. Webbens 10 s mod bookingens op til 18 s → egen opgave [PLAT-611](https://finobo-aps.atlassian.net/browse/PLAT-611): hæv
   timeouts og saml alle timeouts ét sted. Portal-checkets andel af HubSpot-transportens 15 s skrivedeadline (Renés review af
   #475) hører også dertil. *PLAT-544 (timeouts i Meetings) overlapper.*
3. Per-IP rate limit kan omgås med en forfalsket `X-Forwarded-For` (fundet i reviewet af #476, ikke reproduceret) → egen
   opgave [PLAT-612](https://finobo-aps.atlassian.net/browse/PLAT-612) mod `staging`, uden for PLAT-596.
4. `oauth` på API'ets service key → kunne vælges. Portalvagten står som bygget i #475.
5. Hvem får dead-letter-alarmen → en sikkerhedsgruppe, så alle medlemmer får en mail. *Action group med `armRoleReceivers`
   (Monitoring Reader). Rollen giver `*/read` på hele subscriptionen, også prod-logs, så René valgte en ny gruppe: **Platform Operations** (`6ad9f57a-bb3e-4ca5-a70c-5cde438befe0`) får Monitoring Reader på subscription-niveau, ikke Platform Developers (#474).
   Alarmen fyrer én gang, indtil køen er tom.*
6. Runtime-identiteten deltes med web og mail router, så de også havde Service Bus-rollerne → accepteret dengang; siden har hver app sin egen identitet (D196).
7. Jira-opgave til Turnstile → nej. Kun rate limit indtil videre (N1).

### Besvaret af René 2026-10-15, efter reviewet af #482 (slice 4)

1. Eksternt review af #482 (PLAT-609), fem punkter. 1, 2 og 5 er rettet og pushet (`b3da0783`, CI grøn): sendet venter kun på send-budgettet og ikke på request-tokenet, og porten `IHubSpotUpload` tager ikke længere et `CancellationToken`. Et tabt session-lock eller et processor-stop fanges i `ServiceBusSettlement` uden at rejse en issue. Der er én `FailureReason`-hjælper, og testdubletten bruger produktionsstierne. Et startup-tjek kræver nu `SendTimeout > 0`.
2. `hs_marketable_status` (beslutning 12) er målt, se rækken i §3: ignoreres i stilhed, fejler aldrig. Den bliver i payloaden efter Renés "behold dem alle".
3. Replikaer → horizontal skalering skal ligge langt ude, og vertikal skalering kommer først. Ny opgave [PLAT-617](https://finobo-aps.atlassian.net/browse/PLAT-617) "Run the API on one replica and scale vertically" (Task under PLAT-596, To Do). `bicep/api.bicep` tillader `maxReplicas` 10 i staging og prod og 4 i dev, og en http-concurrency-regel (50 samtidige pr. replika) tilføjer replikaer, når en upstream bliver langsom. Tilstand pr. replika (OTP-forsøgstælleren og uploadens `HubSpotCallBudget` på 4 searches/s og 15 kald/s mod HubSpots 5/s og ca. 19/s pr. konto) er kun korrekt på én replika. PLAT-617 sætter `maxReplicas` til 1 overalt, skalerer CPU og hukommelse og laver pool-regnestykket i `docs/api/reference/data-layer.md` om. Den skal lande før slice 5 og 8 (§4.2).
4. Tracking-samtykke → René valgte **b**. Serveren gater attributionens tracking-id'er på cookie-samtykkerne i `LeadVisit`. Statistics-samtykke: `ga` og `ga_session`. Marketing-samtykke: `gclid`, `gclid__c`, `fbclid`, `ttclid`, `fbp`, `fbc`, `gcl_au`, `ttp`, `li_fat_id`, `np_partnership_attr` og `hubspot_user_token`. Ugatet: UTM-felterne og `landing_page`, som er kampagnedata og ikke identifikatorer. Det går ét skridt videre end v4, der sendte URL-click-id'erne uden samtykke, og justerer "port faithfully" i beslutning 9a og 12 for netop disse felter. Browser-siden (ingen læsning af cookies før samtykke) hører til frontendens web-wiring, PLAT-546. Server-gaten bygges i #482.

### Besvaret af René 2026-10-15, omstruktureringen og #488

1. Stand-in → local og previews bruger `NullHubSpotUpload`, og in-process stand-in'en er væk. Beslutning 4 ændres kun for local og previews, dev skriver stadig til sandboxen.
2. Første kaldested → `POST /onboarding/lead` (erstatter stubben). PLAT-610 dækker kun verificeret telefon, economic-check og selvbooking.
3. Lead-samtykke → **håndhæves ikke indtil videre.** v4 afviste et lead, medmindre ét afkrydsningsfelt var sat: "Jeg accepterer betingelserne for brug og privatlivspolitikken, hvilket inkluderer samtykke til opfølgende kontakt". René afstemmer med virksomheden, hvad der skal håndhæves, og hvad det skal hedde. Nærmeste type fundet: `one_to_one`. **Åbent for René.** Upload-DTO'en tabte `Consents` og `UtmTerm`, fordi intet læser dem.
4. #481 (PLAT-542) lukket som for stor og erstattet af #488 (ca. 616 linjer, ind i integrationsbranchen): GET-tider direkte fra availability-siden. Møde-linket skal tilbyde præcis ÉN længde, og flere er en warning plus 502. Ingen cache, ingen circuit breaker, og 2-ugers link-vinduet står som det er. Booking-info-læsningen og setup bygges senere i PLAT-543 sammen med kalderen. Næste, kædet på #488: PLAT-544.
5. Før release-dev trimmer René sandbox-linket `rbossen` til én længde (PLAT-602). Indtil da svarer tider 502 på dev.
6. #482 (PLAT-609) lukket som for stor, og arbejdet er delt som i §4.2.1.

### Besvaret af René 2026-10-15, sent: reviewet af #487 og oprydning

1. Felt-værdier (#487-reviewet) → `konverteringspunkt__c = "Platform_Onboarding"` og `quiz_navn__c = "Platform Onboarding"`, fordi det her er onboardingen og ikke den gamle beregner. Der sendes kun `phone`, aldrig `mobilephone`. Det tilsidesætter "behold dem alle" i beslutning 12 for netop disse felter. **Konsekvens:** 9 prod-workflows enroller kontakter på `konverteringspunkt__c`, og de, der filtrerer på `Omlægningsberegner_v5`, skal muligvis opdateres til `Platform_Onboarding`, før PLAT-618 skriver til HubSpot.
2. Marketing-datoen (`dato_for_seneste_marketing_h_ndelse__c`) → den danske kalenderdag, som midnat UTC. Zonen ligger i `Core/Primitives/DanishTime`.
3. Send timeout → fast 5 s (`ServiceBusHubSpotUpload.SendTimeout`), ikke konfigurerbar, og kaldes "send timeout". "Budget" er forbeholdt PLAT-618's kaldebudget, som er en rate limit.
4. #483 (`hs_marketable_status`) blev lukket af René uden kommentar. Målingen står stadig under beslutning 12 og i `docs/api/shared/hubspot-upload.md`.

### Spørgsmål 2026-10-16 (beslutningskolonnen er tom med vilje)

Anbefalingerne står i kursiv efter mulighederne. Beslutningen er Renés.

| # | Spørgsmål | Evidens | Muligheder | Beslutning |
| --- | --- | --- | --- | --- |
| 1 | `_gl` med marketing- men uden statistics-samtykke | En fuld side-URL kan bære Google Analytics' cross-domain-parameter `_gl`, som indeholder GA's client id. Med marketing- men uden statistics-samtykke kan det id følge med en fuld side-URL | **a** fjern `_gl`, medmindre der også er statistics-samtykke. **b** accepter, som v4 gjorde | **a** (René 2026-10-19). Gjort i #512, commit `493940e5` |
| 2 | PLAT-617: størrelse på API-replikaen | #510 sætter 1 vCPU / 2 GiB (×2). Container Apps skalerer ikke vertikalt af sig selv, så en større størrelse er en skabelonændring og en ny revision. Listepriser, West Europe, før den gratis tildeling, for én replika der kører hele tiden: se tabellen nedenfor | **a** behold 0,5 / 1 GiB. **b** ×2, 1 / 2 GiB. **c** ×4, 2 / 4 GiB. **d** maks., 4 / 8 GiB | 0,5 vCPU / 1 GiB er sat (René 2026-10-19). Resten håndteres i #510 |
| 3 | PLAT-617: pool-størrelse | `MaximumPoolSize` er 4 i alle miljøer, bundet af dev, hvor 5 previews deler serveren. Staging og prod alene kunne tage 15 | **a** behold 4. **b** pool-størrelse pr. miljø. **c** færre previews. **d** en større server | Håndteres i #510 (René 2026-10-19) |
| 4 | CPU- og hukommelsesalarm på API'et | Tilbudt, ikke bygget. Der er kun én alarm i dag (`DeadletteredMessages`) | **a** byg den som egen opgave. **b** lad være | **a**, med Azures indbyggede alarmer (René 2026-10-19). PLAT-631, draft #518 ind i integrationsbranchen: metric-alarmerne `CpuPercentage` og `MemoryPercentage` over 80 % i gennemsnit over 15 min, dev, staging og prod, den eksisterende action group. En API-release kræver nu action group'en fra `main.bicep`, så `deploy-infrastructure.yml` skal køre før API-releasen på dev |
| 5 | Konvention for property-navne som konstanter | Ca. 30 HubSpot-property-navne er literals i upload-koden, et mønster sat i #487. PLAT-618 S4 vil definere de 13 first-touch-navne ét sted. 33 navne på PLAT-622-branchen, hvert sat præcis ét sted og ingen i mere end én fil. Genbrug kommer først i S4, hvor de 13 first-touch-navne skrives ved create og tjekkes ved update | **a** lad stå. **b** konvertér som egen lille opgave | afventer René (han bad om mere information) |
| 6 | PLAT-618 Q3: backoff-plan og vindue | `fb118f41`: 1, 2, 4, 8 og 16 min før levering 2-6, ca. 31 min i alt. v4: cron hvert kvarter, 6 forsøg, ca. 1,5 time. [04 §1.3](04-levering-service-bus.md) foreslog 30 s, derefter 2 min, for søgelag | **a** fordobling fra 1 min (31 min). **b** et længere vindue nærmere v4 (hæver lock-fornyelsen og den tid, en slot holdes). **c** andet. *a* | **a** (René 2026-10-19) |
| 7 | PLAT-618 Q4: hvor lærer processoren `maxDeliveryCount`? | Bicep sætter 6. For selv at dead-letter på sidste levering, med en grund og en Sentry-issue, skal processoren kende tallet. At læse det fra Service Bus kræver Manage (Data Owner) | **a** bicep-`@export` sendt som `HubSpotUpload__MaxDeliveryCount` og påkrævet ved startup (som `fb118f41`). **b** en C#-konstant 6 ved siden af bicep-værdien (to kopier). **c** lad mægleren dead-lettere: ingen issue, kun alarmen. *a* | **a**, valgt af orkestratoren 2026-10-19, René spurgte hvor værdien ligger (`bicep/modules/service-bus.bicep:77`). Kan omgøres |
| 8 | PLAT-618 Q5: skal processor-fejl give en Sentry-issue? | En manglende Data Receiver-rolle, en manglende kø eller en fejl i handleren betyder, at intet modtages, så DLQ-alarmen aldrig fyrer. Beslutning 2 nævner kun give-up-eventet | **a** issue "HubSpot upload processor failed" kun for de fejl, andre logges. **b** kun log. *a* | **a**, "så vi kan reagere" (René 2026-10-19) |
| 9 | PLAT-618 Q6: hvad gater "PLAT-617 lander før PLAT-618"? | #510 er et åbent draft mod `staging`. Den når PLAT-540-branchen kun via staging, integration og PLAT-540. `api.bicep` i dag: maks. replikaer dev 4, staging 10, prod 10. Budgettet er pr. replika | **a** byg og merge S1-S4 nu, og gat release-dev af PLAT-540-arbejdet på, at #510 er synket ind. **b** gat merge af S1 ind i PLAT-540-branchen. **c** gat start af S1. *a* | **a**, kun release-dev (René 2026-10-19). I Jira blokerer PLAT-617 PLAT-540 |
| 10 | PLAT-618 Q7: hvilket trin blokerer de 9 prod-workflows på `konverteringspunkt__c`? | Sandboxen `149544227` har 19 workflows, alle deaktiverede. Prod har ingen `HubSpot__PortalId` eller nøgle, så prods API registrerer ingen upload og sender intet. Planen siger "før PLAT-618 skriver til HubSpot" | **a** blokér kun seeding af prods nøgle. **b** blokér merge af S1. **c** blokér release-dev. *a* | "ingen prod endnu" (René 2026-10-19), så det blokerer intet nu |
| 11 | PLAT-618 Q8: hvilket trin blokerer lead-samtykket? | v4 afviste et lead uden det ene afkrydsningsfelt. I dag håndhæves intet, men hvert lead sender `hs_legal_basis = "Freely given consent from contact"`. Beta (staging) skriver til sandboxen, så rigtige beta-brugeres kontakter ville lande der. At håndhæve på serveren ændrer sandsynligvis kontrakten for `POST /onboarding/lead`, som slice 3 frøs | **a** blokér kun prod. **b** blokér release til staging (beta). **c** blokér merge af S1. *b* | René 2026-10-19: "`hs_marketable_status` skal være sat, før der sendes til HubSpot". `LeadWrite` sender allerede feltet som true, men HubSpot ignorerer det i stilhed via API'et (målt 2026-10-15, beslutning 12). I prod sættes det af workflowene "Set konverteringspunkt & opret deal". Afklaring sendt til René: mente han en samtykke-gate? |

Spørgsmål 2, priser pr. måned for én replika, der kører hele tiden (West Europe, listepriser før den gratis tildeling):

| Størrelse | Ca. pris |
| --- | --- |
| nu, 0,5 vCPU / 1 GiB | 16-55 USD |
| ×2, 1 vCPU / 2 GiB | 32-110 USD |
| ×4, 2 vCPU / 4 GiB | 63-221 USD |
| maks., 4 vCPU / 8 GiB | 126-442 USD |

### Rutinebeslutninger 2026-10-16 (orkestratoren)

Små valg, jeg selv har truffet, og som René kan vende.

1. PLAT-618 deles i S1-S4 (§4.2.1). S2-S4 er nye søskende-sub-tasks under PLAT-540, fordi PLAT-618 er en Subtask og ikke kan have børn.
2. Intet linjegulv (Renés regel fra 2026-10-15, "under ca. 700, intet gulv"), så der er 4 PRs, selv om S3 og S4 hver er omkring 120 linjer.
3. Ingen dedupe i forbrugeren (PLAT-618 Q9 a). Afsendelsen har duplicate detection på `MessageId`, og forbrugeren er idempotent: search og derefter en PATCH med de samme værdier.
4. PLAT-622 følger v4's kildekode frem for [01](01-v4-hubspot-upload.md) i rengøreren: alle 11 tracking-id'er renses, og `sanitizeString` er porteret. 01 er rettet.
5. PLAT-617 dropper den eksplicitte HTTP-skaleregel. Container Apps' standardregel vækker dev og previews fra nul.
6. PLAT-544 afviser slots med længde nul som misdannede (502 `bad_gateway`), ligesom slut ≤ start.

### Spørgsmål 2026-10-19, PLAT-610 (beslutningskolonnen er tom med vilje)

P står for PLAT-610 (§4.4). Anbefalingerne står i kursiv efter mulighederne. Beslutningen er Renés.

| # | Spørgsmål | Evidens | Muligheder | Beslutning |
| --- | --- | --- | --- | --- |
| P1 | Hvordan holdes en person uden `marketing_information`-samtykke ude af HubSpot ved telefonen og Ja/Nej? | §4.4.2. Gaten sidder kun på `/onboarding/lead` (PLAT-633), og handleren opretter kontakten, når search intet finder. Verify bærer samtykkerne i `lead.contact.consents`, economic-check bærer ingen, og person-rækken findes først efter trin 4 | **a** de senere skrivninger opdaterer kun og opretter aldrig: ingen kontraktændring, men et miss fra søgelag kan ikke skelnes fra et afslag, en eksisterende kontakt opdateres stadig, og det afviger fra v4. **b** hver request på sine egne samtykker, med `consents` på economic-check: kontraktændring, og et påkrævet felt kræver labelen `contract-breaking-change`. **c** læs person-rækken: findes ikke endnu og kræver en ny tabel. **d** samtykket i den signerede proof: auth-kode i både C# og TypeScript, og den når ikke booking. *b, med `consents` påkrævet som i `ContactInput`* | **b** (René, 2026-10-19). Hver request gates på sine egne samtykker: verify på `lead.contact.consents`, og `POST /onboarding/economic-check` får et påkrævet `consents`-felt, som kræver labelen `contract-breaking-change` |
| P2 | Hvilken `konverteringspunkt__c` får et Ja? | v4 skriver `Diamant: Omlægningsberegner_v5` ([01 §3.2](01-v4-hubspot-upload.md#32-contact-senere-opdateringer-delvise-payloads)). #487-reviewet omdøbte kun basisværdien til `Platform_Onboarding`. Feltet er fri tekst (beslutning 7). Prod-workflowet `4676998387` "Opret Leadtype = Diamant, hvis "Diamant" i konverteringsp…" enroller på teksten Diamant (`docs/hubspotSync/workflow-dependencies.md:593`), og deal-workflowet `4677154037` på kendt og ikke Selvbook (`docs/hubspotSync/deal-trace.md:294`). Sandboxens workflows er slået fra, og prod skriver intet endnu (spm. 10, 2026-10-16) | **a** `Diamant: Platform_Onboarding`. **b** behold `Diamant: Omlægningsberegner_v5`. **c** en anden værdi. *a* | **Platform_Onboarding** (René, 2026-10-19). Ja beholder basisværdien. `leadtype__c = Diamant` og `resultat__ja_nej_til_okonomitjek_2 = Ja` sendes stadig. Prod-workflowet `4676998387` enroller på teksten "Diamant" i `konverteringspunkt__c`, så før prod skal det enrolle på `leadtype__c` eller `Platform_Onboarding` i stedet (hører med til spm. 7 og de 9 prod-workflows) |
| P3 | Skal `auto_ai_svar__c` med ved Ja/Nej i PLAT-610? | v4 sender AI-teksten ved Ja og, hvis den ikke er tom, ved Nej ([01 §3.2](01-v4-hubspot-upload.md#32-contact-senere-opdateringer-delvise-payloads)). Teksten genereres med fornavnet som input ([01 §10](01-v4-hubspot-upload.md#10-persondata-der-sendes)). Requesten bærer i dag to tekster, `result.aiNarrative` og `result.lowRiskAiNarrative`, og PLAT-466 er merget (#468). §4.2 lægger feltet i PLAT-607 (slice 9), og beslutning 13a nævner Ja/Nej i det minimale lead, men ikke beregningsfelterne | **a** lad feltet ligge i PLAT-607. **b** send `aiNarrative` i PLAT-610. **c** send begge tekster i PLAT-610. *a* | Vent på PLAT-607 (René, 2026-10-19). Renés position: "I don't even think the AI answer should be sent to HubSpot. It's only for the audit." **Afgjort 2026-10-20:** feltet sendes aldrig, heller ikke i PLAT-607 (beslutning 1 i "Besluttet af René 2026-10-20, PLAT-607" nedenfor). PLAT-610 sender aldrig `auto_ai_svar__c` |
| P4 | Hvad tæller som "a beta run" i PLAT-610's DoD? | Webben kalder hverken verify eller economic-check endnu (PLAT-546). Beta får integrationsbranchen først med ship-PR'et, som kræver slice 0-8, også PLAT-543, PLAT-601 og PLAT-600. Dev skriver også til sandboxen (beslutning 4). Bruno har haft et Dev-miljø siden #530 (PLAT-602) | **a** en Bruno-tur mod dev efter Renés release-dev: lead, send, verify og economic-check, og derefter kontakten læst i sandboxen. **b** vent på beta efter ship-PR'et. **c** vent på en browser-tur efter PLAT-546. *a* | Færdig, når det er testet i en preview-branch (René, 2026-10-19). En preview får ingen `HubSpotUpload__*`-indstillinger (`bicep/api.bicep`: "a preview gets none of these, so it keeps the null upload"), så endpointene svarer, som de skal, men intet når HubSpot. Se P5 |
| P5 | Hvordan testes HubSpot-skrivningen i en preview? | Følger af P4: en preview har den null-upload, så skrivningen kan ikke ses i sandboxen derfra. Dev har processoren og skriver til sandboxen (beslutning 4) | **a** previewen tjekker endpoint-adfærden, og skrivningen tjekkes på dev efter merge, som 2026-10-19. **b** previews sender til devs kø uden egen processor, så devs processor skriver til sandboxen. **c** hver preview får sin egen kø og processor | **c** (René 2026-10-20), **udført** (PLAT-653, #543): hver preview får sin egen kø `sbq-hubspot-upload-pr<N>`. "The preview should be able to test EVERYTHING in development." |
| Ship | Hvornår skal integrationsbranchen i `staging`? | Forudsætninger (handoff §0f): `deploy-infrastructure.yml` for STAGING køres først, da den ikke har kørt der, og `contract-breaking-change`-labelen sættes (economic-check kræver nu `email` og `consents`). | | |

### Besluttet af René 2026-10-20, PLAT-607

1. **AI-teksten:** `auto_ai_svar__c` sendes **aldrig** til HubSpot. AI-teksten gemmes kun i auditten i vores database.
2. **Trigger:** beregningsresultatet uploades, når beregningen faktisk kører, altså på vej til `/result`. Webben kalder
   API'et for at køre beregningen, og API'et regner, giver resultatet til uploaden og returnerer det til webben, så
   brugeren ser det. Ikke med initial lead, hvor v4 sendte det.
3. **Prod-gate:** hele onboarding-flowet med ALLE properties skal uploades, før der releases til prod, ellers mistes
   kundeoplysninger. Det må lande i bidder, men alt skal være med før prod.
   **Ændret 2026-10-20 (René):** husstand og forbrugsgæld blokerer ikke prod og ligger i PLAT-651. Resten af PLAT-607 blokerer stadig.
   **Præciseret 2026-10-20 (F5.3 c):** de fem `auto_*`-fakta uden Raadtilbolig-kilde (ændringsår, zone, gns. m²-pris, energimærke, CVR på adressen) udelades for nu. René: "For now, leave them out. It's not used for anything anyway."
4. **Omfang:** alt, hvad den gamle app sender (`Omlægningsberegner_v5`-flowet i v4-repoet, opgjort i
   [01](01-v4-hubspot-upload.md)), undtagen `auto_ai_svar__c`. Det skæres i flere PRs i denne rækkefølge: bolig først, så
   resultat, så lån, så husstand (onboarding) og forbrugsgæld, og så videre. Det behøver ikke være i én PR.

### Spørgsmål 2026-10-20, PLAT-607 (beslutningskolonnen er tom med vilje)

F står for PLAT-607 (§4.5).

| # | Spørgsmål | Evidens | Muligheder | Beslutning |
| --- | --- | --- | --- | --- |
| F1 | Hvor får beregnings-endpointet e-mailen og marketing-samtykket fra? | §4.5.1. `POST /calculators/refinancing/public` bærer kun `propertyValue`, `valueSource`, `zipCode` og `loans` (`RefinancingCalculatorRequest.cs:17-45`), og proof'en kun telefonen (`PhoneVerifiedProof.cs:8`). E-mailen er uploadens eneste nøgle, og hver skrivning kan oprette kontakten (`ContactWriteHandler.cs:28`), så samtykke-gaten skal sidde her. Økonomitjekket løste det samme med `email` og `consents` i body'en (P1 b, `AcceptEconomicCheckRequest.cs:26,33` på #536). Webben kalder endnu ikke endpointet (`docs/platform-flows.md:1003`) | **a** `email` og `consents` på `POST /calculators/refinancing/public`, som økonomitjekket: kontraktændring og frontend-sub-task. Et påkrævet felt kræver labelen `contract-breaking-change`. **b** verify lægger e-mail og marketing-samtykke i proof'en, og beregningen læser dem: ingen ændring i `openapi.json`, men auth-kode i C# og TypeScript (`phoneVerifiedPayloadSchema`, testvektorerne, `apps/web/src/lib/auth/onboarding-proof.ts`), og verify uden `lead` giver ingen e-mail og dermed ingen upload. **c** et serverside-opslag på telefonen af e-mail og samtykke fra lead eller verify: kræver en ny tabel og Renés godkendelse | **a** (René 2026-10-20). Kontraktændring og frontend-sub-task (PLAT-650) |
| F2 | Hvor kommer boligdataene fra? | §4.5.2. Beregnings-requesten har kun `zipCode`, `propertyValue` og `valueSource`. Adresse, by, boligtype og areal har API'et ved `POST /address/enrich` uden e-mail og ved `POST /onboarding/create-account` (`CreateAccountRequest.cs:28-30`), som ligger efter trin 4 og kun kaldes ved kontooprettelse. Webben har boligen fra enrich-trinnet. Enrichment-cachen er nøglet på adressen, som beregningen ikke bærer | **a** `property` (samme `EnrichedPropertyInput` som create-account) på `POST /calculators/refinancing/public`, i samme kontraktændring som F1 a. **b** boligen sendes ved `create-account`: ingen kontraktændring, men kun for kunder, der opretter en konto, så de andres bolig mistes (beslutning 3). **c** webben sender en adresse eller slug, og API'et slår op i `property_enrichment_cache`: stadig et nyt felt, og en udløbet række giver ingen bolig | **a** (René 2026-10-20). Samme kontraktændring som F1 |
| F3 | Hvor og hvornår skal husstand, løn, bank, formål og forbrugsgæld komme ind? | §4.5.2. API'et modtager ingen af dem, og webbens nye onboarding har kun adressetrinnet (`apps/web/src/features/onboarding/onboarding.store.ts:9-12`). `LoanInput.Category` tillader kun `realkredit` og `banklaan`, og banklånets formål (`boliglan_brugt_til`) har ingen kilde. Formål findes kun som `goals` på create-account, med andre værdier end v4's labels (`GoalInput.cs:16-24`). Alle 39 felter findes i sandboxen. Beslutning 3 kræver dem før prod. Nettolønnen er v4's skatteestimat (`shared/estimateNetMonthlySalary.ts`), som skal porteres | **a** nye felter på beregnings-requesten, som webben sender, når trinnene findes (S4, S5). **b** et eget endpoint for trinnene, når de findes. **c** en ny opgave uden for PLAT-607, stadig som prod-blokker. **d** formålet tages fra create-account's `goals` med en mapping til v4's labels | **c** (René 2026-10-20), men ikke som prod-blokker: PLAT-651. René: "We have household in the API, so it will be provided later once the frontend has this integrated into the onboarding. It's not blocking for prod release, that's my mistake to say. But it should be fairly easy to implement afterwards." |
| F4 | Realkredit-slot 4 og 5 | Sandboxen mangler de 20 slot-4- og slot-5-properties (målt 2026-10-20), og `antal_g_ld_i_realkredit_bolig_1` har kun `1`, `2` og `3`. Sandboxen er en kopi af prod fra 2026-10-14 (§5). Prod er ikke læst. Beregningen tager højst 4 lån (`CalculatorFieldRules.cs:13`), v4 5 (`submitInitialLeadMulti.ts:37`), så slot 5 kan aldrig fyldes. En ukendt property eller option giver 400, og hele skrivningen dead-letteres | **a** opret slot 4 (10 properties som slot 3) og option `4` i sandbox og prod, og drop slot 5. **b** send kun slot 1-3, og udelad et fjerde realkreditlån og `antal` ved fire. **c** opret slot 4 og 5 som v4. **d** sænk beregningens maksimum til 3 `realkredit`- og 2 `banklaan`-lån (kontraktændring) | **d** (René 2026-10-20; 3 + 2 efter at det gamle `MaxLoans = 4` viste sig at tælle hele arrayet, også banklån). René: "We're hit by a HubSpot limit that the company has chosen to continue with, so we have to fix our platform contract to match that." Egen slice S0 (PLAT-645), kontraktbrydende, uafhængig af #536. Slot 4 og 5 oprettes aldrig |
| F5 | Raadtilbolig-fakta | §4.5.3. v4 sendte ni `auto_*`-felter fra Resights (`submitInitialLeadMulti.ts:224-245`), plus den offentlige vurdering i `boligv_rdi_*`. API'ets binding af `/v2/bolig` læser hverken datoer, år, zone, m²-pris, energimærke eller CVR (`HousingQueryV2.cs:11-54`), og den offentlige vurdering bruges kun i værdistigen. Om Raadtilbolig leverer resten, er ikke undersøgt. Motorens zone er storby eller ukendt, ikke by- eller landzone | **a** spike på `/v2/bolig`, og derefter læser serveren felterne fra `enrichmentData`, som webben ekkoer (S6). `EnrichedProperty.cs:61-66` siger dog, at intet felt læses ud af blobben på en klients vegne. **b** felterne publiceres typede i enrich-svaret og `EnrichedPropertyInput` (kontraktændring). **c** felterne udelades, og hullet accepteres trods beslutning 3 | **Afgjort 2026-10-20, se §4.5.5.** F5.1 b: cache-rækken beholder fakta server-only, og et miss henter igen. F5.2 b: nøglen er sluggen fra `property.enrichmentData.slug`. F5.3 c: de fem uden kilde udelades for nu (beslutning 3) |

### Spørgsmål 2026-10-20, efter S1 (beslutningskolonnen er tom med vilje)

Q står for spørgsmål efter S1 (#539 og #540 er merget).

| # | Spørgsmål | Evidens | Muligheder | Beslutning |
| --- | --- | --- | --- | --- |
| Q1 | Beregnings-requesten bærer postnummeret to gange. Hvilket skal HubSpot få, og skal en uoverensstemmelse afvises? | Top-level `zipCode` bruges af beregningen, `property.zipCode` går til HubSpot. De kan være uens: et review viste, at 8000 mod 2300 giver 200, og at 2300 sættes i kø. Uændret efter S2, S3 og S6 | **a** afvis en uoverensstemmelse med 400. **b** accepter, og HubSpot får `property.zipCode` (som nu). **c** accept, og HubSpot får `zipCode` | |
| Q2 | Skal den indloggede `POST /calculators/refinancing` også uploade? | Ruten kører samme beregning, men uploader intet (§4.5.1), mens beslutning 2 siger "uploades, når beregningen kører" | **a** kun `/public` uploader. **b** den indloggede rute uploader også og læser e-mail og samtykke fra personen (egen slice) | |
| Q3 | `"loans":[null]` giver 500 i stedet for 400 på begge beregnings-ruter. Skal det rettes? | Fandtes før S0: null-elementet passerer valideringen, og `loan.ToLoan()` kaster. `CreateAccountRequest.cs:80` har samme mønster, utestet | **a** en separat Jira-bug uden for epicen. **b** lad det ligge. Den ikke-Production response-contract-kontrol kaster også på en afbrudt requests tomme body: samme bug-sag? | |

### Besluttet af René 2026-10-20, efter review og sandbox-test af S2 (#544) og S3 (#542)

Begge PR'ers payloads er testet i sandboxen før merge: #544 6 kontakter og 155 værdier, #542 16 kontakter og 600
værdier, alle option-værdier accepteret og læst tilbage uændret. Kø, processor og endpoint-wiring indgik ikke.

| #   | Spørgsmål | Evidens | Beslutning |
| --- | --- | --- | --- |
| R1  | Er hver beregning hele sandheden for kontaktens beregningsfelter? | En genberegning med færre lån efterlod 25 gamle værdier (slot 2-3, `boliglan_*`, `banklan_1_*`, noter og datoer), og en genberegning under vand efterlod `friv_rdi_ekstern__c` på 1.700.000 | **b**: "never empty a field" gælder fortsat. 0 udelades, hvor koden gør det i dag, og ubrugte slots sendes ikke. Forældede værdier accepteres |
| R2  | Fylder et banklån `realkreditl_n_*`, når der ikke er et realkreditlån? | v4 gør det (`submitInitialLeadMulti.ts:118-119`) | **a**: som v4 |
| L1  | Længdegrænser på lånets `note` og `otherVariableRateType` | v4 havde 2000 og 120 tegn. Uden grænse giver en lang note en 400 fra HubSpot, og hele skrivningen dead-letteres | **a**: `[MaxLength(2000)]` og `[MaxLength(120)]` i #542 (kontraktændring, rammer også create-account; webben i PLAT-650) |
| L3  | `boliglan_brugt_til` har ingen kilde | Hverken requesten eller onboarding-lånet bærer et "brugt til"-felt | **b**: udelades, som F5.3 |
| L5  | Bank-slots | `banklan_2_*` findes ikke i sandboxen | Slots forbliver 3 realkredit + boliglån + 1 banklån. Der oprettes ikke `banklan_2_*` |
| J1  | PLAT-620 (beregnings-eventet) | Flyttet ud tidligere | Beholdes (René 2026-10-20) |
| N   | Navne | René gennemgår navne tæt | `AddProperty`, `FormatWhenPositive(number)`, `PrimaryLoanRateTypeOption`, `MortgageRateTypeOption`, `FirstPropertyFreeEquity`, `lookupTimeout`, `raadtilboligOptions`, `purchaseDate`, `knownYear`. Et navn valgt af orkestratoren (`AddHomeFields`) blev ændret |

### Spørgsmål 2026-10-21 (beslutningskolonnen er tom med vilje)

Q1-Q3 ovenfor står uændret åbne. Kun nye spørgsmål her.

| # | Spørgsmål | Evidens | Muligheder | Beslutning |
| --- | --- | --- | --- | --- |
| F6 | Skal beregningens svar vente på fakta-opslaget? | Som bygget (#545) venter svaret på opslaget, og ved et miss i `property_enrichment_cache` op til `Raadtilbolig:TotalTimeout` (10 s) | **a** vent som nu. **b** send svaret, og hent fakta uden for requesten | |
| IP | `client_ip_address` er `::ffff:127.0.0.1`, når API'et kaldes direkte (ingen trusted proxy-headers fra webben) | Set live på #549-previewen 2026-10-20 | **a** flyt det til PLAT-612 som "udelad det, medmindre den er offentlig". **b** lad det ligge | |
| J2 | Jira-oprydning | PLAT-646 skal til Done, og PLAT-610 er Done (en forkert kommentar sagde "stays In Progress"). Begge overgange blev afvist af permission-klassifikatoren. PLAT-607 har kun PLAT-650 (frontend) tilbage. PLAT-602 er besvaret af previews | René flytter PLAT-646 og PLAT-610 i hånden. Skal PLAT-607 lukkes? | |
| PLAT-612 | PLAT-612 B1-B7 og staging `deploy-infrastructure.yml` før shippet | Planen for PLAT-612 ligger på branchen `fix/PLAT-612-client-ip-and-rate-limit-keys` | | |

### Spørgsmål 2026-10-21, bookings (beslutningskolonnen er tom med vilje)

BK står for booking-arbejdsordren (§4.7). Sandboxen er læst 2026-10-21, portal `149544227` med `accountType: SANDBOX`, kun
læsning.

| # | Spørgsmål | Evidens | Muligheder | Beslutning |
| --- | --- | --- | --- | --- |
| BK1 | Hvilket af kontaktens møder tæller i aflysningstjekket? | §4.3 matcher ±60 s på rækkens `starts_at` (plan.md:215-219, v4 `hubspotMeetingLookup.ts:50`). Sandboxen: `hs_meeting_outcome` er en `enumeration` med `SCHEDULED`, `COMPLETED`, `RESCHEDULED`, `NO_SHOW` og `CANCELED`. Et møde, der flyttes via HubSpots bekræftelsesmail, får en anden starttid (eller `RESCHEDULED`, ikke målt), så ±60 s finder det ikke, og efter BK2 kan personen booke et møde nummer to. API'et kan ikke selv flytte et møde ([05 §1](05-double-booking-guard.md#hvad-hubspot-dokumenterer-om-book-kaldet)). Prod har et workflow for selvbookere, der aflyser (`4677012708`, `docs/hubspotSync/workflow-dependencies.md:331`) | **a** som §4.3: mødet ±60 s fra rækkens tid, og kun `CANCELED` frigiver. **b** som a, og `RESCHEDULED` frigiver også. **c** ethvert tilknyttet møde med en fremtidig `hs_meeting_start_time`, der ikke er `CANCELED`, spærrer: fanger et flyttet møde, men spærrer også for møder booket uden om API'et (05 nr. 7: eksisterende kunder kan have andre møder med Finobo) | |
| BK2 | Hvornår tæller "ikke fundet" som slettet? | §4.3 siger "ældre end fx 10 min" (plan.md:222-224). Kontraktens docs lover allerede, at et nyt forsøg booker, "once the attempt is old enough to count as gone" (`docs/api/modules/meetings.md:45-47`). Om et slettet møde forsvinder fra associations, og hvor længe en ny bookings association er om at dukke op, er ikke målt: sandboxen har 0 møder (`hubspot-list-objects` på meetings) | **a** 10 min som skitsen. **b** en anden grænse. **c** aldrig: "ikke fundet" spærrer til `starts_at`, hvorefter rækken bliver `elapsed`, og sætningen i meetings.md rettes | |
| BK3 | Hvad gør bookingen, hvis meeting-linket kræver et formularfelt? | v4 sender `mobilephone` fra telefonen, når linket kræver det, og fejler på ethvert andet felt (`hubspotSchedulerClient.ts:222-228`). §5 siger, at det eneste påkrævede felt må være `mobilephone` (plan.md:650-651). René 2026-10-15: "Der sendes kun `phone`, aldrig `mobilephone`" (plan.md:719), og Scheduler skriver formularfelterne på kontakten. Requesten bærer `phone` netop til det (`Core/Modules/Meetings/MeetingAttendee.cs:4`, `BookMeetingRequest.cs:44-52`). Sandboxens `rbossen` kræver ingen felter (§5), og prods link er ikke læst | **a** som v4: `mobilephone` fra `phone`, når linket kræver det, og ethvert andet felt giver 502. **b** ethvert påkrævet felt er et fejlkonfigureret link: warning og 502 som ved flere længder (`HubSpotMeetingScheduler.cs:25-31`), og `phone` læses ikke af bookingen | |
| BK4 | Skal `Diamant: Selvbook` bag marketing-samtykke-gaten? | Alle andre upload-kald sidder bag `MarketingConsentGate`, fordi "Any write can create the contact" (`Api/HubSpot/MarketingConsentGate.cs:8`, `HubSpotUpload/HubSpot/ContactWriteHandler.cs:28`). `POST /meetings/book` har ingen `consents` (`BookMeetingRequest.cs`), og kontrakten er frosset siden slice 3. Scheduler opretter eller finder selv kontakten ved bookingen (svaret har `contactId`, §4.3), så personen er i HubSpot efter en booking, hvad gaten end gør. N2: valget af tid er samtykket til Selvbook. §4.4.2 b sagde, at samme form "passer på PLAT-600's booking-request senere" | **a** ingen gate: N2, og bookingen har allerede lavet kontakten. Ingen kontraktændring. **b** `consents` på book-requesten og `MarketingConsentGate` foran skrivningen: kontraktændring (`contract-breaking-change`, hvis feltet er påkrævet) og en frontend-sub-task, og bookingen opretter stadig kontakten |  **Ændret 2026-10-26 (PLAT-697):** booking kræver nu marketing-samtykke og proof'en, tjekket på serveren: uden samtykke svarer `POST /meetings/book` 400, før HubSpot kaldes, så Selvbook skrives kun med samtykke (se 9) |
| BK5 | Må implementeren booke i din kalender for at måle det, sandboxen ikke kan vise? | Uden en booking er det ikke målt, hvad HubSpot svarer for en optaget tid (v4 læser `subCategory` med `NOT_AVAILABLE` eller `SLOT` eller beskedteksten, `hubspotSchedulerClient.ts:248-262`, og den eneste konkrete værdi står i en test-fixture, 05 §1; **Målt 2026-10-27:** se [05 §1](05-double-booking-guard.md#hvad-hubspot-dokumenterer-om-book-kaldet)), om en booking sætter `hs_meeting_outcome = SCHEDULED`, hvornår associationen (`typeId 199`, læst) dukker op, hvad en aflysning, en flytning og en sletning gør, og om API'ets scopes læser associations (§5, `bicep/README.md:712`). Sandboxen har 0 møder. Dev, previews og staging booker på `rbossen` (`bicep/api.bicep:164-173`), så hver booking lander i din Office 365-kalender | **a** implementeren booker på K1's preview med plus-adresser: to bookinger af samme tid med samme og med en anden e-mail, og du aflyser, flytter og sletter ét møde hver, før K4 bygges. **b** du booker selv, og agenten læser tilbage med sandboxens læseværktøjer. **c** ingen måling: v4's regler står, og det måles først på beta | |
| BK6 | Skal en tid, som en anden persons aflyste møde holder, kunne bookes igen før mødetiden? | §4.3: konflikt på tiden alene giver "tiden er taget" uden HubSpot-opslag (plan.md:210-211). Aflyser den anden person, frigiver HubSpot tiden, og `GET /meetings/slots` viser den igen, men vores åbne `booked`-række holder `(meeting_slug, starts_at)` lukket til `starts_at`, så den næste får 409 `conflict` på en tid, listen tilbød. Aflysningstjekket kan ikke slå den anden persons møde op, fordi rækken kun har HMAC'en af e-mailen og intet HubSpot-id (§4.3) | **a** som §4.3: accepter det. **b** gem book-svarets `contactId` på rækken, så tjekket kan læse den kontakts møder: en ny kolonne i en godkendt tabel og et HubSpot-id gemt mod §4.3. **c** drop indekset på tiden, og overlad (iii) til HubSpot | |

### Spørgsmål 2026-10-21, PLAT-651 (beslutningskolonnen er tom med vilje)

| # | Spørgsmål | Evidens | Muligheder | Beslutning |
| --- | --- | --- | --- | --- |
| H1 | Skal husstanden skrives, når husstanden ændres (link, unlink, patch), med samtykket læst i databasen? | Husstanden findes kun bag login. `create-account` opretter altid én voksen og ingen børn (`OnboardingService.cs:61`), og ingen pre-konto-rute bærer den (§4.8.2). De tre skrivninger svarer med snapshottet, som har kalderens e-mail, og `PersonService.ListConsentsAsync` giver samtykket | **a** ja, ingen kontraktændring og ingen frontend-sub-task. **b** husstanden lægges som felter på `create-account` eller den offentlige beregning: kontraktændring og frontend-sub-task, og webben skal spørge før kontoen findes | |
| H2 | Hvor kommer faste udgifter, bank og forbrugsgæld fra? | Ingen kilde i API'et: `LoanInput.Category` tillader kun `realkredit` og `banklaan`, og der er ingen kolonne for udgifter eller långiver. Webben har kun invitationen (`apps/web/src/features/household`). Bank er et select med 79 options, og en ukendt værdi dead-letterer hele skrivningen | **a** valgfrie felter, kun sendt videre og ikke gemt, på en eksisterende request (den offentlige beregning har allerede e-mail og samtykke): kontraktændring og frontend-sub-task. **b** gemt i nye tabeller og sendt fra login-endpoints (CREATE TABLE kræver din godkendelse). **c** ud af PLAT-651, indtil frontenden har trinnene. Ved a: er banken en fast liste (valideret, 52 synlige værdier) eller fri tekst | |
| H3 | Netto-lønnen: den gemte værdi eller v4's skatteestimat? | Husstanden gemmer netto, som kunden selv skriver, og den er højst lig brutto (`EconomyWrite.cs`). v4 estimerede netto af brutto (`shared/estimateNetMonthlySalary.ts`, 2026-satser, København), og §4.5.3 skrev, at estimatet skulle porteres | **a** den gemte værdi, intet portes. **b** port v4's estimat og send det. **c** send brutto og udelad netto, når kunden ikke har skrevet netto | |
| H4 | Hvordan bliver `goals` til `beregner_formaal_med_forloebet`? | `GoalInput.Kind` har syv værdier, v4 seks labels (`shared/onboardingProfile.ts:36-44`), og feltet er fri tekst. En kunde kan have flere goals, v4 havde ét formål. Entydige: `home_renovation` til `Renovering`, `purchase` til `Køb noget stort`, `other` til fri tekst. Uafklarede: `debt_reduction` (`Samle gæld` eller `Hurtigere gældsafvikling`), `monthly_savings` (`Højere rådighedsbeløb`?), `savings_buffer` og `education` (ingen v4-label). `bank_change` har ingen goal | **a** kun de tre entydige, resten udeladt, og det første goal vinder. **b** dit eget valg pr. kind, og alle goals samles med ` / `. **c** send goal-kindens eget navn for dem uden v4-label | |
| H5 | Skal husstands- og formåls-skrivningerne sætte `konverteringspunkt__c = Platform_Onboarding`? | §4.5.3 sætter det på hver skrivning. Prod-workflowene filtrerer på `Platform_Onboarding` og sætter konverteringspunkt og opretter deal, og §4.4.1 sendte kun egne nøgler. En husstandsændring dage senere kan nulstille et senere konverteringspunkt, fx `Diamant: Selvbook` | **a** udelad, kun egne nøgler. **b** sæt det som på de øvrige skrivninger | |
| H6 | Hvornår sendes formålet? | `create-account` har `goals`, e-mail og samtykke i requesten, men e-mailen er ikke bevist, før koden fra `confirm-account` er brugt, og kontoen kan aldrig blive bekræftet. `confirm-account` har kun `flowId` og kode, så e-mail og samtykke skal læses i databasen | **a** `create-account`, bag `contact.consents`, som `economic-check`. **b** `confirm-account`, med e-mail og samtykke fra databasen: bekræftet e-mail, men en ny læsning og en ny hjælper | |

### Spørgsmål 2026-10-21, PLAT-652 (beslutningskolonnen er tom med vilje)

| # | Spørgsmål | Evidens | Muligheder | Beslutning |
| --- | --- | --- | --- | --- |
| T1 | Hvor kommer marketing-samtykket fra ved et telefonskift fra profilen? | `POST /auth/phone/confirm` bærer kun `flowId` og `code` (`ConfirmPhoneChangeRequest.cs`). Uploaden sender kun bag `MarketingConsentGate` (§4.4.2), og en skrivning for en ukendt e-mail opretter kontakten. Personen er logget ind, og `PersonService.ListConsentsAsync` giver den gemte tilstand pr. type. En konto uden gemt beslutning tæller som ikke givet | **a** læs det gemte `marketing_information` og send kun ved givet: ingen kontraktændring, ca. 10 linjer i gaten, men en kunde uden samtykke får ikke sit nye nummer i HubSpot. **b** ingen gate, fordi personen er kunde: simplest, men en person, der har afvist marketing, oprettes eller opdateres alligevel, og det er den regel PLAT-633 og P1 b sætter. **c** ingen upload: ingen kode, og PLAT-652 lukkes, men en kontakt i HubSpot beholder det gamle nummer. | |
| T2 | Skal et telefonskift sætte `konverteringspunkt__c = Platform_Onboarding` igen? | `VerifiedPhoneWrite.From` sender `phone` og `konverteringspunkt__c` (`VerifiedPhoneWrite.cs`). For en eksisterende kunde overskriver det feltets nuværende værdi (fx `Diamant: ...`, eller det en booking satte). Prod-workflows enroller på teksten i feltet (`Opret Leadtype = Diamant`, `4676998387`, og deal-workflowet, P2 i §4.4). Sandboxens workflows er slået fra, så en sandbox-test viser det ikke | **a** genbrug uændret: ingen ny kode, men et telefonskift kan genenrolle prod-workflows eller overskrive en senere værdi. **b** kun `phone` ved et skift: en ekstra parameter eller en lille skrivetype (ca. 30-50 linjer ekstra), og onboardingens verify-skrivning er uændret. | |
| T3 | Hvad sker der, når personens e-mail ikke er kontaktens e-mail i HubSpot? | Search er på `email` (`ContactWriteHandler.Search`), uden gemt HubSpot-id. Sekundære adresser findes. Skiftede personen e-mail (PLAT-209), står den nye adresse ikke på kontakten, ingen skrivning opdaterer HubSpot ved et e-mailskifte, og et miss opretter en ny kontakt med kun `phone`, konverteringspunkt og `subscriber` (samme dubletrisiko som lead'et i §4.4.2) | **a** accepter: ingen kode, sjælden (kun efter e-mailskifte, med samtykke), dubletten er en opgave for HubSpot-oprydning. **b** update-only-flag på skrivningen, så et miss intet opretter: ca. 200-300 linjer i handleren (§4.4.2 a), og et søgelag-miss er ikke til at skelne fra et skifte. **c** en senere skrivning ved e-mailskifte, der lægger den nye adresse på kontakten: eget Jira-punkt, intet her. | |

### Spørgsmål 2026-10-21, PLAT-620 (beslutningskolonnen er tom med vilje)

E står for beregnings-eventet. Sandboxen er læst 2026-10-21 (portal `149544227`, `accountType: SANDBOX`), kun `GET`.

| # | Spørgsmål | Evidens | Muligheder | Beslutning |
| --- | --- | --- | --- | --- |
| E1 | Hvor kommer sandbox-definitionens form fra? | `GET /events/v3/event-definitions` giver `total: 0`, så `pe149544227_calculator_form_submit` findes ikke. v4 sender `email` (lowercased), `hs_page_url` (prod-hosten `laaneberegner.finobo.dk` hardcodet), `hs_page_title` ("Finobo Låneberegner"), `hs_session_id` (= `hutk`) og `konverteringspunkt` med det hardcodede navn `pe310519663_calculator_form_submit` (`server/features/hubspot/visitEventClient.ts:5`, `:41-50`). Prods property-typer er ikke læst | **a** læs prods definition én gang med `hubspot_prod`-læseværktøjerne og spejl den. **b** byg den ud fra v4's payload, typerne gættet | |
| E2 | Hvem opretter definitionen i sandboxen? | MCP-nøglen har `behavioral_events.event_definitions.read_write`. Intet er oprettet | **a** en agent via API'et med MCP-nøglen. **b** René i UI'et | |

### Besvaret af René 2026-10-21 (svaret ordret efter pilen, min kommentar i kursiv)

- **E1** → "a". *Prod er læst 2026-10-21 med `HUBSPOT_PROD_SERVICE_KEY`, kun `GET`, portal `144844872` (`STANDARD`). Prod har ingen `calculator_form_submit`-definition, hverken som `pe144844872_…` eller som v4's `pe310519663_…` (begge 400 "does not exist"). Se E3.*
- **E2** → "b, you tell me what to create". *Der er intet at spejle, så intet oprettes, før E3 er besvaret.*
- **PLAT-652** → "has to wait for now".
- **PLAT-651** → "I need a more deep dive into this task, since I've not developed the Household module, so before starting anything here, we need a deep dive into the code and architecture, what's missing before being able to send to HubSpot and so on". *En dybdegennemgang er startet. Intet implementeres før den.*
- **Bookings** → "You are free to start the Bookings, for K1". *K1 (PLAT-543) er startet. K2-K5 venter.*
- **BK1** → "Idk". **BK2** → "Idk". *Begge måles under BK5, før K4 bygges, og kommer tilbage med evidens.*
- **BK3** → "Idk, I hope it's not required". *Rutinevalg i K1: b, et påkrævet formularfelt er et fejlkonfigureret link (warning og 502 som ved flere længder). Prods link er ikke læst.*
- **BK4** → "No". *Ingen samtykke-gate på `Diamant: Selvbook` og ingen kontraktændring (a).* **Ændret 2026-10-26 (PLAT-697):** booking kræver nu marketing-samtykke og proof'en, tjekket på serveren (se 9).
- **BK5** → "Yes". *Implementeren må booke på `rbossen` med plus-adresser og melder hver booket tid.*
- **BK6** → "Yes, if it's calcelled aka. not occupied, ofcause it can be booked again". *Om det bliver b (gem `contactId`) eller c (drop indekset på tiden og lad HubSpot afvise), afhænger af K1's måling af HubSpots svar for en optaget tid, og kommer tilbage før K3.*
- **`konverteringspunkt__c`** → "can always be set, which means it can be overwritten if someone does so later". *Det giver H5 b, T2 a, og K5 sætter `Diamant: Selvbook` som planlagt.*

### Spørgsmål 2026-10-21, PLAT-620 efter prod-læsningen (beslutningskolonnen er tom med vilje)

| # | Spørgsmål | Evidens | Muligheder | Beslutning |
| --- | --- | --- | --- | --- |
| E3 | Hvad skal PLAT-620 sende, når prod ikke har beregnings-eventet? | Prod (`144844872`) har tre definitioner, alle oprettet 2026-09-16, `MANUAL`, på contacts (`0-1`): `pe144844872_diamant` ("Diamant — har sagt ja til opkald"), `pe144844872_guld` ("Guld — telefonnummer verificeret") og `pe144844872_selvbook` ("Selvbook — moede booket"; beskrivelsen nævner "dedup sker hos Obsidian"). Fælles properties: `consent_marketing` (enumeration), `fbclid`, `gclid`, `ttclid`, `konverteringspunkt`, `landing_page`, `lead_source`; dertil `okonomitjek_svar` (diamant), `telefon_verificeret_tidspunkt` (guld), `booking_tidspunkt` og `modetidspunkt` (selvbook). v4 sender til `pe310519663_…`, som ikke er prods portal, og logger kun fejlen til konsollen (`visitEventClient.ts:5`, `:53-63`), så v4's event er formentlig aldrig landet. Intet i planen sender de tre | **a** drop PLAT-620: v4's event har intet mål. **b** PLAT-620 sender de tre prod-events ved deres trigger-punkter (økonomitjek Ja, verificeret telefon, booking), med definitionerne spejlet i sandboxen. **c** opret `calculator_form_submit` i prod og sandbox og send som v4 | |

### Besvaret af René 2026-10-22 (svaret ordret efter pilen, min kommentar i kursiv)

- **F6** → "Yes, it should wait, if the cache is empty". *a: som bygget i #545. Intet at gøre.*
- **Q1** → "Why does it carry it twice? Can't we just reduce it to 1 instead?". *Se Q1b nedenfor.*
- **Q2** → "No, not currently". *a: kun `/public` uploader.*
- **Q3** → "No, lets just get it fixed". *Ingen separat Jira-bug. To rettelser er startet under PLAT-607 mod integration: `fix/PLAT-607-null-loan-item` (`"loans":[null]` giver 400 på begge beregnings-ruter og create-account) og `fix/PLAT-607-aborted-response-check` (response-contract-kontrollen springer en afbrudt request over).*
- **IP** → "No, don't we get the client Ip? Why is it incorrect? I believe it should be fixed, so that we upload the correct data". *Se IPb nedenfor.*

### Spørgsmål 2026-10-22, opfølgning på Q1 og IP (beslutningskolonnen er tom med vilje)

| # | Spørgsmål | Evidens | Muligheder | Beslutning |
| --- | --- | --- | --- | --- |
| Q1b | Hvilket postnummer bliver tilbage på `/public`? | Den offentlige request arver fra den indloggede (`PublicRefinancingCalculatorRequest : RefinancingCalculatorRequest`), og motoren læser basens `zipCode` (`RefinancingCalculatorRequest.cs:67`). S1 (#539) tilføjede `property` som `EnrichedPropertyInput`, samme type som create-account, og den har sit eget påkrævede `zipCode`. HubSpot læser `property.zipCode` (`CalculationWrite.cs:51`). Den indloggede rute har intet `property`, så den beholder `zipCode`. `ZipCode` er `required` i basen, så en subtype kan ikke droppe den: requesttyperne skal deles op. Webben sender ingen af de nye felter endnu (PLAT-650), så den skal ændres under alle omstændigheder | **a** `/public` dropper top-level `zipCode`, og motoren læser `property.zipCode` (kontraktændring på `/public`, den indloggede rute er uændret). **b** `/public` beholder `zipCode`, og `property` får en egen type uden `zipCode` (create-account beholder `EnrichedPropertyInput`) | |
| IPb | Hvilken del af IP'en skal rettes? | Gennem webben får API'et klientens IP: webben sender `x-finobo-client-ip` med `x-finobo-proxy-secret` (`TRUSTED_PROXY_SECRET`, `web-container-app.bicep:169`), og `ClientIpResolver` bruger den (læst i koden, ikke målt live; PLAT-612 E4 måler det). `::ffff:127.0.0.1` på #549 kom af, at Bruno kaldte API'et direkte: uden webbens header bruger API'et forbindelsens IP, og `TrustedProxy:KnownNetworks` er ikke sat, så ingressens `X-Forwarded-For` ignoreres (`docs/api/shared/client-ip.md`). Gennem webben er værdien forfalskelig: webben tager `x-real-ip` eller den **første** post i `x-forwarded-for`, som klienten selv vælger (`configure-transport.ts:33`), så enhver IP kan havne i HubSpot og i rate limiteren. PLAT-612 slice 1 retter det: webben tager den sidste post, API'et `TryParse`'er. Web-halvdelen er frontend-teamets kode (B4). Ingen kunde-vej kalder API'et direkte | **a** PLAT-612 slice 1: webbens vej giver den rigtige IP, som ikke kan forfalskes. **b** a, og desuden stoler API'et på ingressens `X-Forwarded-For`, så direkte kald (Bruno) også får den rigtige IP | |

### Spørgsmål 2026-10-22, efter prod-tjekket (beslutningskolonnen er tom med vilje)

Prod er kun læst 2026-10-22; evidensen står i [07](07-prod-check.md). Alle 110 properties, uploaden skriver, findes i prod med samme type og samme options som i sandboxen, så ingen kontaktskrivning fejler i prod. Prods workflows kan ikke læses (403, nøglen har intet `automation`-scope), så workflow-billedet er udledt af sandbox-kopien, hvor alle flows er slået fra. Bookingerne venter på HubSpot (Round Robin-sæder i sandboxen).

| # | Spørgsmål | Evidens | Muligheder | Beslutning |
| --- | --- | --- | --- | --- |
| BK3b | Hvad gør K1 med prod-linkets påkrævede felter? | Prod-linket `dsoerensen/selvbook-okonomitjek` (v4's) kræver formularfeltet `mobilephone` og ét samtykke, `380001343` (Marketing Information). `rbossen` i sandboxen har ingen af dem (målt). K1 behandler i dag et påkrævet formularfelt som et fejlkonfigureret link, med warning og 502 (rutinevalg BK3 b), så hver booking mod prods link ville give 502. Telefonen er verificeret før bookingen (OTP-proof). K1 besvarer allerede påkrævede samtykker | **a** K1 sender `mobilephone` fra det verificerede nummer, og sandboxens nye Round Robin-link sættes op som prods (samme felt og samtykke), så testen fanger det. **b** prods link ændres, så `mobilephone` ikke er påkrævet | |
| BK7 | Holder det unikke indeks på `(meeting_slug, starts_at)` med round robin? | Prods link er `ROUND_ROBIN_CALENDAR` med 10 medlemmer og kun 30 min (målt). Planen beholdt indekset, fordi begge links var personlige (§4.7). Med round robin kan to kunder booke samme tid hos to forskellige rådgivere, og indekset afviser den anden, som HubSpot ville tage imod. Det er ikke en risiko for dobbeltbooking, men det giver færre ledige tider. Hænger sammen med BK6 b/c | **a** drop indekset på tiden, behold "én åben booking pr. person", og lad HubSpot afvise en optaget tid (som BK6 c). **b** behold indekset | |
| BK9 | Hvor kommer bookingens `startsAt` og `endsAt` fra? | K1 svarede med den ønskede start og `endsAt` som starten plus setup'ens længde, og af book-svaret blev kun `calendarEventId` læst (§4.7.4). Svaret har `start` og `end` i ISO 8601, begge påkrævede ([create-meeting](https://developers.hubspot.com/docs/api-reference/2026-03/scheduler/meetings/create-meeting)). `duration` er dokumenteret i minutter, men målt i millisekunder (#559). K2 gemte ingen sluttid, så `already_booked` kunne ikke svare med mødets slutning | **a** `start` og `end` fra HubSpots svar, og sluttiden i en ny kolonne `ends_at`. **b** som K1: starten plus længden | René 2026-10-27 → "endsAt kommer fra at man tager starts_at og tilføjer længden af mødet. Vi får faktisk også sluttidspunkt retur fra HubSpot, så vi burde egentlig bare bruge start og sluttidspunkterne vi får fra HubSpot. På den måde sikrer vi os også at hvis vi ændre i møde længden i HubSpot, så forstår koden det allerede." *a, i K3 (PLAT-683). `ends_at` er påkrævet på `booked` (check constraint), sættes også til den ønskede slutning ved reservationen og beholdes på `unknown`. Setup'ens længde sendes stadig i book-kaldet. Et 200-svar uden læsbar `start` og `end` er stadig et booket møde: det får den ønskede tid og linkets længde, en warning og ingen rådgiver.* |
| BK10 | Hvad sker der med en åben række, hvis tid er passeret? | §4.3 gjorde kun et passeret `booked` til `elapsed`. Indtil K4 (PLAT-684) spærrer et `unknown` og en `pending` med udløbet lease med 409 `in_progress` (fail-closed), så uden en regel spærrede de personen, indtil rækken udløb efter 30 dage | **a** enhver åben række (`pending`, `unknown` eller `booked`), hvis `starts_at` er passeret, bliver `elapsed`, og det nye forsøg indsættes. **b** kun `booked`, som §4.3 | René 2026-10-27 → "For Q2, gå med a". *Et møde, hvis tid er passeret, kan ikke dobbeltbookes. Sker i insert-transaktionen, før det nye forsøg indsættes (K3, PLAT-683).* **Droppet 2026-10-27:** med overlap-reglen behøver en passeret række ingen statusændring (§6). |
| P6 | Skal platformens leads ind i "Omlægningsberegner"-flowene? | `Platform_Onboarding` (Renés navn, #487) matcher ingen flow, der filtrerer på "contains Omlægningsberegner", bl.a. "Omlægningsberegner - Nurture flow" og resultat-mailen, som v4's `Omlægningsberegner_v5` udløste (udledt af sandbox-kopien). Det matcher derimod "Set konverteringspunkt & opret deal" (deal, marketing-status, abonnement `380001343`), "Opdater lifecycle stage til 'ny'" og en TikTok-webhook. Workflow `4676998387` tilmelder på `konverteringspunkt__c` contains "Diamant", ikke på `leadtype__c` (handoff §0e tog fejl), så kun `Diamant: Selvbook` når det. Ja-skrivningen sætter `leadtype__c` selv | **a** flowene ændres i HubSpot til også at matche `Platform_Onboarding`, før prod. **b** vi sender en værdi, der indeholder "Omlægningsberegner". **c** bevidst: platformens leads skal ikke i de flows. Uanset valg: et `automation`-læsescope på prod-nøglen gør det muligt at læse de rigtige flows i stedet for kopien | |

### Besvaret af René 2026-10-22, efter prod-tjekket (svaret ordret efter pilen, min kommentar i kursiv)

P6 hed P3 i chatten, men P3 var allerede brugt ovenfor.

- **BK3b** → "Can't we just use Phone Number instead of Mobile Phone Number? Like Prod sets both, which is of no use. We should just use Phone Number". *K1's request bærer allerede `phone` (`BookMeetingRequest.Phone`), men K1 sender ingen formularfelter til HubSpot. K1 udfylder nu linkets `phone`-felt med nummeret, og et påkrævet felt, K1 ikke kan udfylde, er stadig et fejlkonfigureret link (502). Linket skal spørge efter `phone` i stedet for `mobilephone` (René retter prods link og opretter sandboxens Round Robin-link sådan). Tjekkes, når flowene rettes: om Selvbook-SMS-flowene sender til `mobilephone`, som platformen ikke skriver.*
- **BK7** → "a. The same timeslot with another adviser is absolutely allowed". *Intet unikt indeks på tiden; "én åben booking pr. person" består, og HubSpot afviser en optaget tid (som BK6 c). Gælder K3.*
- **P6** → "I will have the flow updated in HubSpot. You should do nothing. It's fine for now that it doesn't work". *Intet at gøre i koden.*
- **Q1b** → "b". *`/public` beholder top-level `zipCode`, og beregningens `property` får en type uden `zipCode`; HubSpot læser top-level `zipCode`. Create-account beholder `EnrichedPropertyInput`. Kontraktændring på `/public` (PLAT-650 skal følge).*
- **IPb** → "b". *PLAT-612 slice 1, og API'et stoler desuden på ingressens `X-Forwarded-For`, så direkte kald får den rigtige IP.*
- **E3** → "I'm not sure what this event is for? And what is it on the platform currently? Is it necessary in HubSpot?". *Forklaret i chatten 2026-10-22; afventer René.*
- **PLAT-651** → "I'll have a look at household soon".
- **PLAT-612 B1-B7** → "You can start the rate limits and client IP if you want". *Slice 1 (klient-IP) kræver ingen B-beslutning og er startet. Slice 2-4 venter på B1.*

### Besvaret af René 2026-10-22, sent (svaret ordret efter pilen, min kommentar i kursiv)

- **Q1b, omgjort** → "#575, go with a instead". *`/public` dropper top-level `zipCode`, og motoren og HubSpot læser `property.zipCode`, så adresse, postnummer og by kommer fra samme post. `EnrichedPropertyInput` er uændret, og den indloggede rute beholder `zipCode`. #575 omskrives.*
- **BK8** (telefonformatet i bookingen) → "+4523232351". *E.164 uden mellemrum, som K1 allerede sender. Spurgt: skal uploadens `ContactPhone.Spaced` også skifte til det format, så kontaktens `phone` ikke skifter?*
- **E3** → "Lets just leave it for now, without sending it". *PLAT-620 sender intet indtil videre.*
- **PLAT-612 B1** → "a". *Lagdelt nøgle. Slice 2 starter med B2's foreslåede tal (10 gange, 4 gange for `otpSend`), som René kan ændre i review. Slice 3 og 4 afventer, hvad "changed direction" betyder for web-delen.*
- **Jira** → "a, yes. b we've changed direction". *a: en Bug-sag og egen gren for Sentry-hullet (klient-IP-headere i Sentry-events). b: frontend-sub-tasken oprettes ikke; spurgt hvad den nye retning er.*

### Besvaret af René 2026-10-23, rådgiveren i bookingsvaret (svaret ordret efter pilen, min kommentar i kursiv)

- **A1** (billedets form) → "data-URI". *`photo` er en data-URI i `BookMeetingResponse`, intet billed-endpoint (§4.10).*
- **A2** (navnenes kilde) → "Hent det fra HubSpot". *Owner-opslaget giver fornavn, efternavn og e-mail. Entra bruges kun til billedet.*
- **A3** (billedet vist til kunder) → "Ja det må de gerne".
- **A4** (Jira) → "Ja lav gerne en sub-task til det". *PLAT-672 under den nye Task PLAT-671 "HubSpot integration for leads and bookings". René vil have alle HubSpot-sager under PLAT-596 samlet under PLAT-671; typeskiftet fra Task til Subtask kan kun laves i Jira-UI'et.*
- **A5** (owner-id i K2) → "Ja det er en god ide". *K2's `meeting_booking` får en kolonne til owner-id, så `already_booked` kan bære rådgiveren uden mødeopslag.*
- **A6** (PLAT-540 og PLAT-607, der har egne subtasks) → "a". *De forbliver Tasks under PLAT-596 ved siden af PLAT-671. René flytter de øvrige HubSpot-Tasks ind under PLAT-671 i Jira-UI'et.*
- **A7** (billedet som egen sub-task) → "Ja lav sin egen sub-task". *PLAT-673 under PLAT-671.*
- **A8** (frontend-sub-task til resultatsiden) → "Ja der skal laves en sub-task". *PLAT-674 under PLAT-671, tildelt René indtil videre.*
- **A9** (#559 ud af draft) → "Jeg skal nok sørge for at få 559 merged og ud af draft når den er klar".
- **A10** (timeouts i #559, `8e543c37`) → "Nej nej, behold timeout som nu!" og "Og så må vi bare leve med at de er lave". *Begge læsninger 3 s (`ReadTimeout`), booking-POST'en 6 s (`BookTimeout`). PLAT-611 hæver og samler dem.*

### Besluttet af René 2026-10-27

**2026-10-27, bookingguarden lagt om (René).** BK1 og BK2 blev målt i sandboxen: en aflysning giver `CANCELED`, en flytning giver det samme møde med ny tid og `RESCHEDULED`, en sletning fjerner mødet, og et nyt møde kan læses 1,5-1,7 s efter book-svaret. René valgte BK1 c og BK2 (ikke fundet tæller som væk efter leasen), men begge udgik samme dag. Ombookning i stedet for afvisning blev droppet: Scheduler-API'et kan ikke flytte eller aflyse ("Reschedule through this API" er ikke understøttet), HubSpots interne aflysningskald afviser kald fra en server, og en CRM-sletning efterlader eventet i rådgiverens Outlook. **Beslutning:** en person må have flere møder på forskellige tider, som i v4. Forbudt er to møder for samme person på overlappende tider. Én rådgiver har ét møde pr. tid, og det sikrer HubSpot (en optaget tid giver 400 `TIME_SLOT_NOT_AVAILABLE`). K3 (PLAT-683) holder reglen med ét forsøg ad gangen pr. person (leasen) og et overlap-tjek mod personens åbne rækker. BK10 (`elapsed`) udgår. K4 (PLAT-684) droppes for nu. Kanten, hvor kunden flytter et møde via mailen og derefter booker præcis den tid hos os, er accepteret.

### Besluttet af René 2026-10-28

**2026-10-28, rådgiver-dobbeltbooking accepteret indtil videre (René).** Releasen er i denne uge, så den samme rådgiver kan blive dobbeltbooket, når to kunder booker samme tid i samme øjeblik. Det er målt i sandboxen 2026-10-27: begge fik 200, og rådgiveren fik to møder på samme tid. Kommer bookingerne efter hinanden, afviser HubSpot den anden med 400 `TIME_SLOT_NOT_AVAILABLE`. Rettelsen kommer efter releasen: en Postgres-lås pr. 15-minutters slot i mødet, holdt over setup, booking og afgørelse, med kort ventetid og ellers 409 `in_progress` (kommentar på PLAT-601).

### Besluttet af René 2026-10-30

**2026-10-30, et overlap med et `unknown` giver 409 `conflict` (review fra mmm-finobo på #621).** Intet flytter en `unknown`-række igen, nu hvor K4 (PLAT-684) er droppet, så 409 `in_progress` ville bede personen prøve igen i mindst 30 dage uden at lykkes. Svaret er 409 `conflict`, så web beder om en anden tid, og det er stadig fail-closed. `in_progress` gives kun, når et forsøg for personen faktisk kører (leasen i `StartAsync`).

**2026-10-30, aflysning via mailen accepteret (René).** Aflysningstjekket (beslutning 10) forsvandt med K4, så et møde, personen aflyser eller flytter via HubSpots bekræftelsesmail, beholder sin `booked`-række (samme start giver 200 `already_booked` med det aflyste møde, en overlappende 409 `conflict`), og René accepterer kanten indtil Graph-bookingen (PLAT-728), uden at den håndteres gennem HubSpot.

**2026-10-30, almindeligt indeks på `email_key` (René, mulighed a).** Overlap-tjekket læser personens `booked`- og `unknown`-rækker efter `email_key`, og det partielle unikke indeks `where status = 'pending'` kan ikke bruges til `status = ANY(...)`, så K3's migration tilføjer `meeting_booking_email_key_idx` uden prædikat, da statusserne kommer som parameter.

**2026-10-30, opslag af en andens møde accepteret (René).** Med en phone-verified proof kan man sende en andens e-mail og en starttid og få 200 `already_booked` med start, slut og rådgiverens navn og e-mail ved et `booked` på præcis den start eller 409 `conflict` ved et overlap, hvilket afslører et rådgivningsmøde hos Finobo på det tidspunkt; et forkert gæt booker et rigtigt møde i personens navn med HubSpots bekræftelsesmail, så opslaget er synligt for personen, og René accepterer det sammen med risikoen for booking på en andens adresse, som han allerede accepterede for PLAT-596, og det genbesøges i Graph-bookingen (PLAT-728).

## Næste (2026-10-21)

1. **Bookings:** K1 (PLAT-543) er draft PR #559 (`8ea097fe`), reviewet og rettet (request-tokenet slipper ikke book-`POST`'en, setup-parsningen tåler det samme som v4). BK5-målingen 2026-10-21: hvert book-kald med MCP-nøglen fik 400 `MeetingsBookingSchedulingError.BOOKING_NOT_ALLOWED` (`finobo.dk` og Gmail, med og uden eksisterende kontakt, K1's og v4's præcise request), så intet er booket, og svaret for en optaget tid er stadig ikke målt. **Målt 2026-10-27:** se [05 §1](05-double-booking-guard.md#hvad-hubspot-dokumenterer-om-book-kaldet). Næste skridt er Renés: booking i browseren på `rbossen`, `preview-deploy` af #559 eller linkets indstillinger (René gik i gang 2026-10-22). K2-K5 venter på Renés go. BK1 og BK2 måles under BK5 før K4, og BK6 b eller c afgøres af K1's måling før K3. PLAT-601's tre sub-tasks er ikke oprettet i Jira.
2. **PLAT-651:** dybdegennemgangen er skrevet ([06](06-husstand-gennemgang.md)). HD1-HD6 og de stående H1-H4 og H6 venter på René, før noget starter.
3. **PLAT-620:** E3. **PLAT-652:** venter (René). PLAT-554 (PostHog) efter K2-K4.
4. Frontend: PLAT-546 og PLAT-650. Webben kalder ingen af de nye felter endnu.
5. Før prod: de 9 prod-workflows filtrerer på `Platform_Onboarding`, workflow 4676998387 tilmelder på `leadtype__c = Diamant`, prod-nøglen, og prod-properties og options skal sammenlignes med sandboxens.
