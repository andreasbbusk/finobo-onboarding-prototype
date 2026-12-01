# PLAT-596 HubSpot-Upload: levering via Service Bus (beslutning 2)

Undersøgelse til René, 2026-10-14. Kun læsning: ingen kode, ingen `az`-kald, ingen HubSpot-kald. Kilder er
Microsoft Learn, priser fra Azure Retail Prices API (West Europe, USD, læst 2026-10-14), nuget.org,
developers.hubspot.com, SDK-kildekoden på GitHub og dette repo. "Uverificeret" betyder, at påstanden ikke er
fundet i en kilde eller målt.

Renés spørgsmål til beslutning 2 ([plan.md:66](plan.md)):

> Kan man ikke bruge Azure Service Bus til denne kø, og så have en Azure Function til at læse på køen? Hvis
> uploaden fejler, retryer den. Efter X fejl ryger de i Dead-letter?

## Kort fortalt

- **Mekanismen findes, som René beskriver den.** En besked, der leveres og ikke bliver completed, leveres igen.
  Når leveringstallet overstiger `MaxDeliveryCount` (default 10), flytter brokeren den selv til dead-letter-køen
  med reason `MaxDeliveryCountExceeded`. X er altså `MaxDeliveryCount`
  ([DLQ](https://learn.microsoft.com/en-us/azure/service-bus-messaging/service-bus-dead-letter-queues#maximum-delivery-count)).
- **Første forbehold: redelivery sker straks.** Abandon giver den samme besked igen ved næste receive. Azure
  Functions' retry policies findes ikke til Service Bus-triggeren. Backoff skal derfor laves i handleren, ellers
  bliver X forsøg brugt på få sekunder under en 429 eller et HubSpot-udfald.
- **Andet forbehold: rækkefølge kræver sessions.** De findes kun i Standard og Premium. Med
  `SessionId` = hash af e-mailen behandles en kontakts skrivninger én ad gangen og i rækkefølge. Sessions fjerner
  ikke search-lag. Scheduled re-enqueue bryder rækkefølgen, så backoff må ske i handleren, mens session-låsen
  holdes.
- **Pris:** Standard koster ca. $10/md pr. namespace, og vores volumen ligger langt under de 13 mio. inkluderede
  operations. Tre miljøer koster ca. $30/md. Premium koster $677/md pr. namespace.
- **Netværk:** Standard har ingen private endpoint. Namespace'et nås over et offentligt endpoint med Entra-only
  (`disableLocalAuth`). Key Vault og Postgres bruger private endpoints i dag.
- **Consumer:** En `ServiceBusSessionProcessor` i API'et er den mulighed med færrest nye dele. En Function eller
  Container App-worker giver en ny deployable med egen Sentry-opsætning, og Flex Consumption kræver desuden et nyt
  subnet og zip-deploy.
- **PII:** Dead-letter-køen har ingen TTL og ingen automatisk oprydning. Uden en purge-rutine bliver den samme
  slags ophobning som v4's `failed_leads`, men krypteret at rest og bag RBAC.
- Ingen af Service Bus-mulighederne kræver en ny tabel.

## 1. Passer en kø til det, v4 gør?

### 1.1 Hvad køen skal bære

v4 skriver op til fire gange til samme kontakt pr. gennemløb, på forskellige trin: initial lead, telefon efter
OTP, `Diamant: Selvbook` efter booking og Diamant/Nej på trin 4 ([01 §2](01-v4-hubspot-upload.md#2-trigger-kort)).
Hver skrivning har en delvis payload og laver sin egen search på e-mail, og intet id gemmes
([01 §4](01-v4-hubspot-upload.md#4-dedup-og-identitet), beslutning 5). En besked i køen svarer derfor til én
skrivning: trin, e-mail og den delvise property-mængde, bygget i requesten. Consumeren gør det, `sendToHubSpot` gør
i v4: sanitize, search, first-touch-strip, create eller PATCH, 400-retry med fjernede properties og eventuelt det
custom event ([01 §3](01-v4-hubspot-upload.md#3-properties-pr-objekt), [01 §6](01-v4-hubspot-upload.md#6-fejladfærd)).

Bookingen (Scheduler `POST …/book`) går ikke gennem køen, fordi brugeren venter på svaret. Kun den efterfølgende
PATCH med `Diamant: Selvbook` gør. Det passer til beslutning 11b: `Meetings` deler transporten og kalder uploadens
port for konverteringspunktet ([plan.md:75](plan.md)). Køen er altså specifik for contact-skrivninger og står ikke i
vejen for `Meetings`.

### 1.2 Rækkefølge: hvad sessions løser

- **Uden sessions** garanterer Service Bus køordningen, men ikke behandlingsordningen: "Sequence number on its own
  guarantees the queuing order and the extractor order of messages, but not the processing order, which requires
  sessions" ([message-sequencing](https://learn.microsoft.com/en-us/azure/service-bus-messaging/message-sequencing)).
  To consumers kan behandle skrivning 1 og 2 parallelt. Det sker, når der er flere API-replikaer (staging og prod
  har `maxReplicas` 10, `bicep/api.bicep:121-125`) eller flere Function-instanser.
- **Hvad det koster:** Behandles initial lead (`konverteringspunkt__c = Omlægningsberegner_v5`) efter Selvbook,
  nedgraderes kontakten, og Guld-workflowet re-enroller. Det er v4's åbne spørgsmål 6 i ny form
  ([01, spm. 6](01-v4-hubspot-upload.md#åbne-spørgsmål), [01 §7](01-v4-hubspot-upload.md#7-miljøer-og-test-trafik)).
- **Med sessions** holder en receiver "an exclusive lock on all messages with that session's session ID", og "Only
  one receiver can have a lock on a session". Abandon giver den samme besked igen ved næste receive. Skrivning 2
  starter derfor først, når skrivning 1 er completed eller dead-lettered. Efter en dead-letter "the receiver
  continues receiving subsequent messages from the session". En dead-letter, der sendes tilbage, mister sin plads:
  "the original ordering relative to other session messages is lost"
  ([message-sessions](https://learn.microsoft.com/en-us/azure/service-bus-messaging/message-sessions)).
- **Tier:** "The basic tier of Service Bus doesn't support sessions. The standard and premium tiers support
  sessions." Sessions kan ikke slås til eller fra, efter køen er oprettet
  ([enable-message-sessions](https://learn.microsoft.com/en-us/azure/service-bus-messaging/enable-message-sessions)).
- **SessionId:** højst 128 tegn ([quotas](https://learn.microsoft.com/en-us/azure/service-bus-messaging/service-bus-quotas)).
  SHA-256 af den lowercasede e-mail i hex er 64 tegn. En ren hash kan gættes ud fra en liste med e-mails. Det
  betyder kun noget uden for Service Bus, fordi beskedens body alligevel indeholder e-mailen i klartekst. Logges
  `SessionId` aldrig, er en ren hash nok. Skal den kunne logges, kræver det en HMAC med en vault-nøgle (ny
  hemmelighed, ny linje i `VaultSecretNameTests`).
- **Samtidighed:** `ServiceBusSessionProcessorOptions` har som default `MaxConcurrentSessions = 8` og
  `MaxConcurrentCallsPerSession = 1` ([SDK-kilde](https://github.com/Azure/azure-sdk-for-net/blob/main/sdk/servicebus/Azure.Messaging.ServiceBus/src/Processor/ServiceBusSessionProcessorOptions.cs)).
  HubSpots search er begrænset til "five requests per second per account"
  ([search](https://developers.hubspot.com/docs/api-reference/latest/crm/search-the-crm)), og den grænse deles med
  `Meetings`' recovery-search. Otte samtidige sessions kan altså give 429 i et burst.

### 1.3 Search-lag: hvad køen ikke løser

HubSpot skriver: "It may take a few moments for newly created or updated CRM objects to appear in search
results" ([search](https://developers.hubspot.com/docs/api-reference/latest/crm/search-the-crm)). v4's egen kommentar
siger 30 sekunder til minutter ([01, spm. 7](01-v4-hubspot-upload.md#åbne-spørgsmål)).

- Sessions sørger for, at skrivning 2 venter på svaret fra skrivning 1, men ikke på indekset. En search-miss giver
  derfor stadig create på en eksisterende e-mail. v4 ser det som en 409 og lægger skrivningen som `pending`
  ([01 §6](01-v4-hubspot-upload.md#6-fejladfærd)). HubSpots objekt-reference dokumenterer ikke 409-svaret
  ([object APIs](https://developers.hubspot.com/docs/api-reference/legacy/crm/using-object-apis)).
- **En scheduled message hjælper ikke.** En ens forsinkelse på alle beskeder flytter dem alle lige meget, så
  afstanden mellem skrivning 1's create og skrivning 2's search er uændret. Re-enqueue med `ScheduledEnqueueTimeUtc`
  i en session bryder rækkefølgen: "As the message transitions to the active state, the message is appended to the
  queue as if it had been enqueued at the current instant, which includes assigning a new SequenceNumber"
  ([message-sequencing](https://learn.microsoft.com/en-us/azure/service-bus-messaging/message-sequencing#scheduled-messages)).
  Beskeder, der allerede ligger i sessionen, overhaler den.
- **Det, der hjælper,** er en af tre ting. (a) Behandl 409 som transient og vent i handleren med backoff, fx 30 s og
  derefter 2 min, mens session-låsen holdes. Det er v4's `pending`-klassifikation med kortere ventetid end cronens
  15 minutter. (b) Efter en create kan consumeren gemme create-tidspunktet i session state, så den næste skrivning
  venter, til der er gået X sekunder. Session state er "an opaque binary object" pr. session
  ([message-sessions](https://learn.microsoft.com/en-us/azure/service-bus-messaging/message-sessions#message-session-state)).
  Et tidspunkt er ikke et gemt id, men det er ny logik i forhold til v4. (c) Brug id'et fra 409-svaret til en
  direkte PATCH. Det afviger fra "port logikken som den er" og er derfor et åbent spørgsmål.

## 2. Consumer: tre måder at læse køen

Diagrammet viser flowet for alle tre. Det eneste, der skifter mellem dem, er, hvor `C` kører.

```mermaid
sequenceDiagram
    autonumber
    participant W as apps/web
    participant A as API
    participant Q as Service Bus-kø med sessions
    participant C as Consumer
    participant H as HubSpot
    participant S as Sentry
    W->>A: trin, fx POST /otp/verify
    A->>Q: send skrivning med SessionId og MessageId
    A-->>W: svar, uploaden blokerer ikke brugeren
    Q->>C: næste besked i sessionen, én consumer pr. session
    C->>H: search på e-mail
    C->>H: create eller PATCH
    alt 2xx
        C->>Q: complete
    else 429, 5xx, timeout eller 409
        C->>C: vent med backoff og prøv igen, låsen fornyes
        C->>Q: abandon, når handlerens forsøg er brugt
    else permanent fejl eller sidste levering
        C->>Q: dead-letter med reason uden PII
        C->>S: CaptureError uden identifikatorer
    end
```

### (i) Azure Function med Service Bus-trigger

- **Planer.** Linux Consumption kan ikke køre .NET 10 og ophører 2028-09-30
  ([class library](https://learn.microsoft.com/en-us/azure/azure-functions/functions-dotnet-class-library),
  [migration](https://learn.microsoft.com/en-us/azure/azure-functions/migration/migrate-plan-consumption-to-flex)).
  Tilbage er to muligheder:
  - **Flex Consumption**, den anbefalede serverless-plan. Den kører C# isolated worker på .NET 8, 9 og 10, kun på
    Linux, med én app pr. plan. Deploy sker som zip til en blob-container og ikke som image ("no bring your own
    container"). Den kræver en storage-konto, og app-initialisering timer ud efter 30 s. VNet-integration kræver et
    subnet delegeret til `Microsoft.App/environments`
    ([Flex](https://learn.microsoft.com/en-us/azure/azure-functions/flex-consumption-plan)).
  - **Functions på Container Apps** (`kind=functionapp` i det eksisterende Container Apps-miljø). Den deployes som
    image, og KEDA-reglerne genereres ud fra triggeren. "To enable automatic scaling based on events, enable
    ingress", og hver app skal have en storage-konto
    ([Functions on Container Apps](https://learn.microsoft.com/en-us/azure/container-apps/functions-overview)).
- **Sessions og settlement.** `IsSessionsEnabled = true` på triggeren. `ServiceBusMessageActions` giver dead-letter
  med reason, når `AutoCompleteMessages = false`. "Poison message handling can't be controlled or configured in
  Azure Functions. Service Bus handles poison messages itself." Låsen fornyes, mens funktionen kører, op til
  `maxAutoRenewDuration` (default 5 min)
  ([trigger](https://learn.microsoft.com/en-us/azure/azure-functions/functions-bindings-service-bus-trigger)).
- **Retry.** Retry policies (`FixedDelayRetry`, `ExponentialBackoffRetry`) understøttes kun for Cosmos DB, Event Hubs,
  Kafka og Timer. Service Bus bruger extensionens egen adfærd, som er abandon og redelivery
  ([retries](https://learn.microsoft.com/en-us/azure/azure-functions/functions-bindings-error-pages#retries)).
- **Managed identity.** Identity-based connections understøttes. Scaling bruger Administration API'et, som kræver
  **Azure Service Bus Data Owner** eller en custom role med `Microsoft.ServiceBus/namespaces/*/read`. Uden den "the
  extension silently falls back to using peek-based message estimation"
  ([scaling permissions](https://learn.microsoft.com/en-us/azure/azure-functions/functions-bindings-service-bus-trigger#scaling-permissions)).
- **Netværk.** Key Vault har kun public access fra VPN-adressen (`params/*.bicepparam:12`,
  `bicep/modules/key-vault.bicep:56`) og en private endpoint. En Flex-app skal derfor have VNet-integration for at
  læse `HubSpot--AccessToken`. Det kræver et tredje subnet i `bicep/modules/network.bicep`. Functions på Container
  Apps ligger allerede i VNet'et.
- **Cold start** er ikke målt. Flex kan holde "always ready"-instanser, som koster en baseline.
- **Sentry.** `Sentry.Azure.Functions.Worker` findes kun i 5.x (senest 5.16.3), mens repoet pinner Sentry 6.9.0
  (`apps/api/Directory.Packages.props`). Om `Sentry.Extensions.Logging` og repoets scrubber fungerer i en isolated
  worker-host, er uverificeret.
- **For:** Det er den form, René spurgte efter. Den skalerer til nul, og compute er gratis ved vores volumen (§7).
- **Imod:** Det er en ny deployable. Flex kræver desuden zip-deploy ved siden af image-pipelinen, en storage-konto og
  et subnet. Scale-tilladelsen kræver Data Owner, og Sentry-opsætningen skal laves igen.

### (ii) Container App-worker skaleret af KEDA

- **Præcedens.** PLAT-457 er merget til staging. Entra mail-routeren er en separat Container App med eget image
  (`bicep/entra-mail-router.bicep`, `apps/api/Dockerfile.entra-mail-router`), men den kaldes over HTTP og poller
  ikke. Den kører med én fast replika (`entra-mail-router.bicep`, `minReplicas: 1`, `maxReplicas: 1`). Repoet har
  ingen KEDA-regel og ingen kø i dag (`git grep -i keda` giver intet).
- **Scale-regel.** Container Apps understøtter en custom `azure-servicebus`-regel med managed identity:
  "Scale rules for Azure resources, including … Azure Service Bus … also support managed identity". Polling sker
  hvert 30. s, og cooldown er 300 s
  ([scale-app](https://learn.microsoft.com/en-us/azure/container-apps/scale-app#custom)). KEDA-scaleren kræver
  "Manage access … to get metrics from Service Bus" ([KEDA](https://keda.sh/docs/2.17/scalers/azure-service-bus/)),
  og for en identitet svarer det til Data Owner.
- **Modulet passer ikke direkte.** `bicep/modules/container-app.bicep` har altid ekstern ingress, HTTP-probes på
  `/health` og http-concurrency-reglen (`container-app.bicep:148-160`, `:224-262`). En worker skal enten have en
  `/health`-endpoint eller et udvidet modul. Uden ingress og uden en regel eller `minReplicas` skaleres appen til nul
  "and has no way of starting back up" ([scale-app](https://learn.microsoft.com/en-us/azure/container-apps/scale-app#default-scale-rule)).
- **Previews.** Routeren deployes "never a preview" (`bicep/README.md:29`). Gælder det også workeren, sender
  previewens API til dev's kø, og dev's worker behandler beskederne med dev's kode. Ændrer en PR beskedformatet,
  fejler de beskeder.
- **For:** Den ligner routeren, deployes som image og ligger i VNet'et.
- **Imod:** Det er en ny host, et nyt Dockerfile, en ny bicep-fil og et nyt workflow. KEDA kræver Data Owner, og ved
  vores volumen er `minReplicas: 1` billigere end KEDA (§7).

### (iii) `ServiceBusSessionProcessor` i API'et

- **Form.** En hosted service i `FinoboPlatform.HubSpotUpload` starter en `ServiceBusSessionProcessor`. Der er ingen
  ny deployable, og Sentry-pipelinen, scrubberen, `IIssueReporter`, Key Vault-konfigurationen og API'ets identitet
  genbruges (`docs/api/shared/telemetry/sentry/README.md:149-176`).
- **Build-fælden.** "An `IHostedService` runs during `dotnet build`" (`apps/api/AGENTS.md:372-375`). Registreringen
  skal derfor afhænge af, at et namespace er konfigureret, ligesom `ConnectedRoleStartupCheck` afhænger af en
  connection string.
- **Replikaer.** Staging og prod har én replika, der altid kører (`api.bicep:113-117`). Ved scale-out sørger
  sessions for, at hver kontakt kun har én consumer.
- **Dev skalerer til nul.** Beskeden sendes inde i en HTTP-request, så API'et er vågent, når beskeden lander. Det
  forbliver vågent til cooldown efter sidste request, 300 s ifølge
  [scale-app](https://learn.microsoft.com/en-us/azure/container-apps/scale-app#scale-behavior). For HTTP-regler er det
  uverificeret. En retry, der falder efter nedskaleringen, venter til næste request. En `azure-servicebus`-regel på
  API'et ved siden af http-reglen kunne vække det, og flere regler må kombineres ("begins to scale once the first
  condition of any rule is met"), men det kræver Data Owner. API'et har `activeRevisionsMode: Single`
  (`container-app.bicep:120`), som dokumentationen kræver for non-HTTP-regler.
- **Previews.** Hver preview-API ville køre sin egen processor. Deler previews dev's kø, behandler en preview med
  ukendt kode beskeder fra dev og fra andre previews. Alternativet er en kø pr. preview (`…-pr<N>`), som `api.bicep`
  opretter, og som `preview-cleanup.yml` sletter ved navn, ligesom previewens database.
- **Shutdown.** Stopper replikaen midt i en backoff, udløber låsen, og beskeden leveres igen med `DeliveryCount` + 1.
  Det er at-least-once ([reliability](https://learn.microsoft.com/en-us/azure/reliability/reliability-service-bus#resilience-to-transient-faults)).
- **For:** Mindst ny infrastruktur, og den er nem at slette samlet. Den kræver ingen Data Owner, så længe der ikke er
  en KEDA-regel.
- **Imod:** Uploaden deler CPU med API'et (0,5 vCPU), hvilket er ubetydeligt ved vores volumen. Dev behandler kun,
  når API'et er vågent. Om processoren holder replikaen ude af Container Apps' billigere idle-sats, er ikke målt (§7).

### Hvor koden bor (beslutning 1A)

HubSpot-transporten skal ligge uden for `FinoboPlatform.HubSpotUpload`, fordi `Meetings` er permanent (beslutning
11b), fx i `Infrastructure/HubSpot/` eller et eget transportprojekt. `HubSpotUpload` indeholder beskedformatet,
enqueue-adapteren bag Core-porten, handleren (search, create eller PATCH, first-touch, 400-strip), klassifikationen
af fejl, options og `AddHubSpotUpload`.

| Consumer | Ekstra ud over `HubSpotUpload` | Sletning |
| --- | --- | --- |
| (iii) i API'et | processoren ligger i samme projekt | ét projekt, linjerne i `slnx`, `Dockerfile` og `LayeringTests`, `AddHubSpotUpload`, kaldestederne, bicep for kø, roller og app settings, og manuel sletning af Azure-ressourcen |
| (ii) worker | host-projekt, `Dockerfile.hubspot-upload`, bicep-fil, deploy-workflow | det samme plus host, Dockerfile, bicep-fil og workflow |
| (i) Function | Functions-projekt, function app, plan, storage-konto og (Flex) subnet, zip-deploy-workflow | det samme plus Functions-projekt, storage, plan, subnet og workflow |

Bicep sletter ikke en ressource, der fjernes fra templaten. "No deployment here runs in Complete mode"
(`bicep/README.md:303`), og den inkrementelle tilstand "leaves in place a resource the template no longer declares"
(`README.md:221`). Namespace og kø skal derfor slettes i hånden, når uploaden fjernes. Bruges namespace'et senere til
noget permanent, er det kun køen, der skal slettes.

## 3. Retry og dead-letter

### 3.1 Hvad brokeren gør selv

- `MaxDeliveryCount` er 10 som default. "This behavior can't be disabled, but you can set the max delivery count to
  a large number" ([DLQ](https://learn.microsoft.com/en-us/azure/service-bus-messaging/service-bus-dead-letter-queues#maximum-delivery-count)).
- Lock duration er 1 minut som default og højst 5 minutter, og låsen kan fornyes
  ([locks](https://learn.microsoft.com/en-us/azure/service-bus-messaging/message-transfers-locks-settlement#renew-locks)).
  Processorens `MaxAutoLockRenewalDuration` er 5 min som default ([SDK-kilde](https://github.com/Azure/azure-sdk-for-net/blob/main/sdk/servicebus/Azure.Messaging.ServiceBus/src/Processor/ServiceBusSessionProcessorOptions.cs)).
- I en session tæller det som en levering, når session-låsen udløber. Lukkes sessionen med ikke-completede beskeder,
  tæller det ikke ([message-sessions](https://learn.microsoft.com/en-us/azure/service-bus-messaging/message-sessions#impact-of-delivery-count)).

### 3.2 Backoff

| Måde | Rækkefølge | Bemærkning |
| --- | --- | --- |
| Vent i handleren med fornyet lås | bevares | `DeliveryCount` stiger ikke under ventetiden. Det samlede antal forsøg er handlerens forsøg gange `MaxDeliveryCount`. `MaxAutoLockRenewalDuration` skal være længere end ventevinduet. Den ventende session optager en plads i `MaxConcurrentSessions` |
| Complete og send en kopi med `ScheduledEnqueueTimeUtc` | brydes, kopien får en ny `SequenceNumber` ([sequencing](https://learn.microsoft.com/en-us/azure/service-bus-messaging/message-sequencing#scheduled-messages)) | frigør pladsen. Passer kun til en kø uden sessions |
| Functions retry policy | ikke tilgængelig for Service Bus ([retries](https://learn.microsoft.com/en-us/azure/azure-functions/functions-bindings-error-pages#retry-policies)) | |
| Defer plus session state | kan bevares | kompleks. "Deferred messages won't be purged and moved to the dead-letter queue after they expire" ([DLQ](https://learn.microsoft.com/en-us/azure/service-bus-messaging/service-bus-dead-letter-queues#time-to-live)) |

Til sammenligning gensender v4 hvert 15. minut med 10 minutters backoff, højst 6 gange, og vinduet er dermed cirka
1,5 time ([01 §6](01-v4-hubspot-upload.md#6-fejladfærd)).

### 3.3 Permanent eller transient

| HubSpot-svar | v4 ([01 §6](01-v4-hubspot-upload.md#6-fejladfærd)) | Evidens for klassifikation |
| --- | --- | --- |
| 2xx | success | complete |
| 400 `PROPERTY_DOESNT_EXIST` eller `INVALID_OPTION` | strip og retry op til 3 gange i requesten | portes ind i handleren. Fejler det stadig, er fejlen permanent |
| 400 `INVALID_EMAIL` eller valideringsfejl | `failed` med det samme | permanent, dead-letter med det samme |
| 401 eller 403 | `logCritical`, `pending` | en konfigurationsfejl. Retry hjælper først, når nøgle eller scopes er rettet. Den kan dead-letter'es med alarm og replay'es efter rettelsen, eller have et langt retry-vindue |
| 409 på create | `pending` | search-lag (§1.3), transient |
| 429 `RATE_LIMIT` | ingen retry i requesten, cronen gentager | transient. HubSpot dokumenterer ingen `Retry-After`, og search-svar har ingen rate-limit-headers ([usage](https://developers.hubspot.com/docs/developer-tooling/platform/usage-guidelines)) |
| 5xx, timeout, netværk | ingen retry i requesten, cronen gentager | transient. HubSpot: "Treat 5xx errors from high request volume the same way you'd treat 429s" |
| Mangler `konverteringspunkt__c` | `logCritical` og `failed_leads` | en programfejl, permanent |

HubSpot anbefaler at holde 429 og fejlsvar under "5% of your total daily requests" ([usage](https://developers.hubspot.com/docs/developer-tooling/platform/usage-guidelines)).
Hver retry tæller med.

### 3.4 Dead-letter-køen

- **Hvem ser den.** Peek, receive og purge kræver Azure Service Bus Data Owner, Data Sender (send) eller Data
  Receiver (receive og peek) ([Explorer](https://learn.microsoft.com/en-us/azure/service-bus-messaging/explorer)).
  Menneskegruppen har i dag Reader, Key Vault Secrets Officer og Key Vault Certificates Officer på miljøets resource
  group (`bicep/modules/environment-role-assignments.bicep:40-70`). Ingen kan altså læse køen, før en rolle er
  tilføjet. Portalens Explorer "doesn't support management operations and sessions". Peek af en session-kø virker
  ([message-sessions](https://learn.microsoft.com/en-us/azure/service-bus-messaging/message-sessions)), men om
  Explorers "Resend" fra DLQ'en virker mod en session-kø, er uverificeret.
- **Alarmer.** Der er to slags dead-letter:
  - Consumerens egne dead-letters (permanent fejl, eller sidste levering brugt) kan rapporteres med
    `IIssueReporter.CaptureError` med en konstant titel og uden PII. Det bliver en Sentry Issue, fordi API'et
    rapporterer fra alle Azure-miljøer med én DSN (`docs/api/shared/telemetry/sentry/README.md:182-188`,
    `bicep/modules/shared-app-settings.bicep:44`). En `LogError` alene bliver ikke en Issue (`MinimumEventLevel` er
    `None`, error-handling-skillen).
  - Brokerens egne dead-letters (`MaxDeliveryCountExceeded` efter et crash eller tabt lås, `TTLExpiredException`)
    ser appen ikke. De kræver enten en Azure Monitor-metric-alarm på dead-lettered messages (ny IaC, bicep har ingen
    alarmer i dag) eller et periodisk peek af DLQ'en fra consumeren, der rapporterer antallet. Peek klarer sig med
    Data Receiver og højst 250 beskeder pr. kald ([quotas](https://learn.microsoft.com/en-us/azure/service-bus-messaging/service-bus-quotas)).
  - At web-imaget ikke har nogen DSN, betyder ikke noget her. Al upload-kode kører i backenden.
- **Replay.** Explorers "Resend" sender en kopi, og originalen bliver liggende. Alternativt kan et lille CLI-værktøj
  læse fra `SubQueue.DeadLetter` og sende igen med samme `SessionId`. Det er mere kode at slette. Rækkefølgen er tabt
  ved replay, så en gammel initial lead kan overskrive en nyere Selvbook ([01, spm. 6](01-v4-hubspot-upload.md#åbne-spørgsmål)).
- **Oprydning.** "There's no automatic cleanup of the DLQ", og i DLQ'en "time-to-live isn't observed"
  ([DLQ](https://learn.microsoft.com/en-us/azure/service-bus-messaging/service-bus-dead-letter-queues)). En purge skal
  enten køres i hånden (Explorer "Purge messages") eller bygges som en tidsstyret rutine.
- **DeadLetterReason og beskrivelse.** Microsoft anbefaler exception-typen og stack trace. Det passer ikke her, for
  begge kan bære PII. Brug kun HTTP-status, HubSpots `category` og trinnet. Om HubSpots fejltekster gentager værdier,
  er uverificeret.

## 4. Request-siden

- **Send skal awaites.** Fire-and-forget efter svaret er fravalgt: "A floating task is lost when its replica stops"
  (`docs/api/shared/service-tokens.md:58`). Microsoft skriver det samme om send: "Applications should never initiate
  an asynchronous send operation in a 'fire and forget' manner"
  ([locks](https://learn.microsoft.com/en-us/azure/service-bus-messaging/message-transfers-locks-settlement#settling-send-operations)).
- **SDK-defaults passer ikke til en request.** `ServiceBusRetryOptions` har `MaxRetries = 3`, `Delay = 0.8 s`,
  `MaxDelay = 1 min` og `TryTimeout = 1 min` ([SDK-kilde](https://github.com/Azure/azure-sdk-for-net/blob/main/sdk/servicebus/Azure.Messaging.ServiceBus/src/Primitives/ServiceBusRetryOptions.cs)).
  I værste fald blokerer en send derfor cirka 4 minutter. Senderen skal have et kort budget. Planlagt vedligehold
  afbryder klienten, og "Upgrades typically complete within 30 seconds"
  ([reliability](https://learn.microsoft.com/en-us/azure/reliability/reliability-service-bus#resilience-to-service-maintenance)).
  Med et kort budget går nogle skrivninger tabt i den periode.
- **Når send fejler,** fanger adapteren fejlen. Den logger en warning med `[LoggerMessage]` og kun fejltypen eller
  `ServiceBusFailureReason`, og den rapporterer til Sentry. Det følger rækken "a best-effort side effect failed" i
  error-handling-skillen (`.agents/skills/error-handling/SKILL.md:234`). Brugeren fortsætter, som i v4, hvor
  uploaden aldrig fejler brugeren ([01 §6](01-v4-hubspot-upload.md#6-fejladfærd)). Den skrivning er tabt, som i
  mulighed C. `OtpService.Verify` er synkron og uden I/O (`OtpService.cs:49-52`) og bliver asynkron, hvis den sender
  ([03, spm. 9](03-dotnet-integrationspunkter.md#åbne-spørgsmål)). Fejler Selvbook-skrivningen efter en
  gennemført booking, må det ikke fejle booking-svaret ([01 §8](01-v4-hubspot-upload.md#8-møder-og-booking)).
- **Outbox.** Ved OTP verify findes der ingen databasetransaktion. `OtpService` har "No database: the state is the
  caller's signed cookie" (`OtpService.cs:12-14`). En outbox giver kun atomicitet sammen med en databaseskrivning. Ved
  verify flytter den bare holdbarheden fra Service Bus til Postgres. Den eneste gevinst er, at skrivningen overlever,
  at Service Bus er nede, mens requesten kører. Det transaktionelle argument gælder først ved `create-account`
  (slice 8), som René har lagt uden for PLAT-596 ([plan.md, spm. 5](plan.md)). Der er ingen migrationsceremoni, fordi
  intet er i produktion, men en ny tabel kræver Renés godkendelse.
- **Duplicate detection** findes kun i Standard og Premium. Den afgøres på `MessageId` inden for et vindue på 10 min
  som default, 20 s til 7 dage, og "Scheduled messages are included in duplicate detection"
  ([duplicate-detection](https://learn.microsoft.com/en-us/azure/service-bus-messaging/duplicate-detection)). Den kan
  ikke slås til eller fra efter oprettelsen ([enable](https://learn.microsoft.com/en-us/azure/service-bus-messaging/enable-duplicate-detection)).
  Den dækker en send, hvor kvitteringen gik tabt, og SDK'en sender den samme besked igen. Det kræver, at appen selv
  sætter `MessageId` én gang pr. skrivning.
- **Idempotens hos consumeren.** "Service Bus provides at-least-once delivery"
  ([reliability](https://learn.microsoft.com/en-us/azure/reliability/reliability-service-bus#resilience-to-transient-faults)).
  Search og PATCH med de samme værdier giver det samme resultat, og create efter create giver 409, retry og PATCH.
  Det custom event (#4, [01 §1](01-v4-hubspot-upload.md#1-alle-hubspot-kald)) er ikke idempotent og sendes to gange
  ved redelivery. Om HubSpot re-enroller et workflow, når `konverteringspunkt__c` sættes til den værdi, feltet
  allerede har, er uverificeret.

## 5. Persondata

Beskederne bærer navn, e-mail og telefon, og de bærer attribution (IP, user agent, click-ids, cookies,
`posthog_distinct_id`). Senere kommer økonomi til ([01 §10](01-v4-hubspot-upload.md#10-persondata-der-sendes)).

| | v4 `failed_leads` | Service Bus |
| --- | --- | --- |
| Hvornår ligger data der | kun efter en fejl | hver skrivning, indtil den er completed, og efter dead-letter |
| Kryptering at rest | ukrypteret JSON i Postgres ([01 §10](01-v4-hubspot-upload.md#10-persondata-der-sendes)) | Microsoft-managed keys i Standard og Premium. CMK kun i Premium ([premium](https://learn.microsoft.com/en-us/azure/service-bus-messaging/service-bus-premium-messaging#encryption-of-data-at-rest-in-service-bus)) |
| Retention | `pending` og `failed` slettes aldrig ([01, spm. 10](01-v4-hubspot-upload.md#åbne-spørgsmål)) | køens TTL gælder aktive beskeder. DLQ'en har ingen TTL og ingen oprydning |
| Adgang | alle med databaseadgang | Entra RBAC på data-planet. Med `disableLocalAuth` findes ingen SAS-nøgler ([managed identity](https://learn.microsoft.com/en-us/azure/service-bus-messaging/service-bus-managed-service-identity)) |

- **TTL.** For Standard og Premium er entitetens default det største 64-bit-tal. I Basic er default og maksimum 14
  dage. Desuden gælder: "The time-to-live (TTL) setting on a brokered message isn't enforced when no clients are
  actively listening" ([expiration](https://learn.microsoft.com/en-us/azure/service-bus-messaging/message-expiration)).
  Når dev står på nul, bliver PII altså liggende. I en session gælder: "if there's a single message in the session
  that passes the TTL, all the messages in the session expire" ([message-sessions](https://learn.microsoft.com/en-us/azure/service-bus-messaging/message-sessions#message-expiration)).
  Med `deadLetteringOnMessageExpiration: true` flyttes udløbne beskeder til DLQ'en, hvor PII bliver liggende. Med
  `false` droppes de, og skrivningen er tabt.
- **Hvem kan peeke.** Data Receiver eller Data Owner, tildelt på kø, namespace eller resource group. API-
  identiteten er fælles for API'et og previews' API'er i et miljø (`api.bicep` bruger `names.apiIdentity`);
  routeren og web-appen kører som deres egne identiteter. Får den Receiver på resource group'en, kan enhver preview også
  læse køen. "One identity per job, so none can do another's" (`bicep/modules/managed-identities.bicep:1`) peger mod
  en særskilt identitet til en separat consumer. Den skal oprettes i `platform.bicep`, som kun en Owner kører.
- **Applikationskryptering af body'en** gør, at den, der peeker, kun ser ciphertext. Det kræver nøglehåndtering, og
  et replay-værktøj skal kunne dekryptere. API'et har ingen Data Protection-opsætning i dag.
- **Logning.** Logskabeloner må ikke indeholde e-mail, navn, telefon, contact-id eller `SessionId` som ren hash,
  fordi de når Sentry som uscrubbet breadcrumb-tekst ([plan.md, rutinevalg](plan.md)). Det er sikkert at logge
  `MessageId` (GUID), `SequenceNumber`, `DeliveryCount`, trin, HTTP-status og HubSpots `category`.

## 6. Miljøer og IaC

### 6.1 Namespaces og køer

| Miljø | `ASPNETCORE_ENVIRONMENT` | Namespace (forslag) | HubSpot-portal (beslutning 4) |
| --- | --- | --- | --- |
| local | Development | emulator eller in-process stand-in (§6.3) | sandbox |
| dev og previews | Development | `sbns-dev-platform-finobo`, deles som vaultet (D181) | sandbox |
| staging (beta) | Staging | `sbns-staging-platform-finobo` | sandbox |
| prod | Production | `sbns-prod-platform-finobo` | prod |

- Navnene følger `bicep/naming-convention.md` med company-token, fordi namespace-navne er globale og skal være
  6-50 tegn ([naming rules](https://learn.microsoft.com/en-us/azure/azure-resource-manager/management/resource-name-rules)).
  CAF-forkortelserne er `sbns` og `sbq` ([CAF](https://learn.microsoft.com/en-us/azure/cloud-adoption-framework/ready/azure-best-practices/resource-abbreviations)).
  Staging-navnet er 28 tegn.
- Køens egenskaber: `requiresSession: true` og `requiresDuplicateDetection: true`. Ingen af dem kan ændres senere,
  men det er ufarligt, fordi en kø kan genskabes, så længe intet er i produktion. Dertil `maxDeliveryCount` (X),
  `lockDuration`, `defaultMessageTimeToLive`, `deadLetteringOnMessageExpiration` og
  `duplicateDetectionHistoryTimeWindow`.
- Previews: kø pr. preview, deling af dev's kø eller ingen upload i previews (§2 (ii) og (iii)).

### 6.2 Bicep og RBAC

- **Namespace og kø** er infrastruktur. De hører i `main.bicep` via et nyt modul, som `deploy-infrastructure.yml`
  kører i hånden pr. miljø (`bicep/README.md:8-11`). En preview-kø hører i `api.bicep`, ligesom previewens database
  hører i `migrate.bicep`.
- **Namespace-egenskaber:** `sku: Standard`, `disableLocalAuth: true` og `minimumTlsVersion: '1.2'`. Standard har
  ingen private endpoint og ingen service endpoints. "Configuring IP firewall using the Azure portal is available
  only for the premium tier namespaces. However, you can configure IP firewall rules for other tiers using Azure
  Resource Manager templates" ([premium](https://learn.microsoft.com/en-us/azure/service-bus-messaging/service-bus-premium-messaging#network-security-in-service-bus-premium)).
  En IP-regel for API'et holder dog ikke, fordi miljøets udgående IP'er "might change over time"
  (`bicep/README.md:165-166`). Adgangen hviler derfor på Entra. Premium giver private endpoint ligesom Key Vault og
  Postgres.
- **Roller** tildeles i `bicep/modules/environment-role-assignments.bicep` (via `platform.bicep`, som en Owner
  kører) på resource group-scope, før ressourcen findes, ligesom `runtimeCanReadSecrets` (`:29-38`):

  | Rolle | GUID | Til |
  | --- | --- | --- |
  | Azure Service Bus Data Sender | `69a216fc-b8fb-44d8-bc22-1f3c2cd27a39` | API'et, der sender |
  | Azure Service Bus Data Receiver | `4f6d3b9b-027b-4f4c-9142-0e5a2a2247e0` | consumeren og eventuelt mennesker, der skal peeke |
  | Azure Service Bus Data Owner | `090c5cfd-751d-490a-894a-3ce6f1109419` | kun hvis KEDA eller Functions-scaling skal tælle præcist, eller til mennesker, der skal replay'e |

  GUID'erne er fra [built-in roles](https://learn.microsoft.com/en-us/azure/role-based-access-control/built-in-roles/integration).
  En tildeling kan tage op til fem minutter om at slå igennem ([managed identity](https://learn.microsoft.com/en-us/azure/service-bus-messaging/service-bus-managed-service-identity)).
- **App settings** sættes i `api.bicep`: namespace-FQDN og kønavn. Der er ingen hemmelighed.
  `DefaultAzureCredential` finder API'ets identitet via `AZURE_CLIENT_ID` (`container-app.bicep:198-204`).

### 6.3 Lokalt og i tests

- **Lokalt skal der skrives til sandboxen** (beslutning 4). Der er tre veje:
  - **Service Bus emulator:** en Linux-container plus en SQL Server Linux-container, med mindst 2 GB RAM. Den bruger
    en statisk connection string (`…;SharedAccessKey=SAS_KEY_VALUE;UseDevelopmentEmulator=true;`) og har ingen
    Entra-integration. Sessions slås til med `RequiresSession` i `Config.json`. TTL er højst 1 time, data overlever
    ikke en genstart, og "We don't provide any official support for the emulator"
    ([overview](https://learn.microsoft.com/en-us/azure/service-bus-messaging/overview-emulator),
    [test locally](https://learn.microsoft.com/en-us/azure/service-bus-messaging/test-locally-with-service-bus-emulator)).
    Connection-strengen er kendt og ikke hemmelig. Den er undtagelsen fra "identitet frem for connection string",
    fordi emulatoren ikke kan bruge en identitet.
  - **In-process stand-in** (fx en `Channel<T>`) i Development, når der ikke er konfigureret et namespace. Den bruger
    samme handler og skriver til sandboxen, men har ingen sessions og ingen DLQ.
  - **Dev's namespace med udviklerens identitet.** Det kræver en datarolle til menneskegruppen og en egen kø.
    Ellers konkurrerer den lokale consumer med dev's.
- **Tests:**
  - **Contract-tests** erstatter Core-porten med en `Recording*`-double i test-hosten, som `RecordingAnalyticsClient`
    og `OtpApiHost` gør i dag ([03 §3](03-dotnet-integrationspunkter.md#3-eksisterende-udgående-integrationer)).
  - **Handleren** testes som ren logik: besked ind, HubSpot-svar fra `RecordingHttpHandler`, og ud kommer
    complete, retry eller dead-letter.
  - **SDK-typer** laves med `ServiceBusModelFactory`.
  - **Integrationstest mod emulatoren** med `Testcontainers.ServiceBus` er valgfri. Den kræver to MCR-images, og om
    `mirror-test-images.yml` skal spejle dem (den findes på grund af Docker Hubs rate limit), er uverificeret.

## 7. Pris

Antagelse: 3.000 leads/md i prod × op til 4 skrivninger = 12.000 beskeder/md. Dev, staging og previews har kun
testtrafik. Hver besked koster omkring 6 operations (send, receive, complete, session-accept og -luk, lock-renew),
altså cirka 72.000/md. Dertil kommer tomme receives fra en lyttende processor. Et groft overslag er 10⁵-10⁶ pr.
consumer pr. md, og det er ikke målt. Priserne er fra Retail Prices API for West Europe, 2026-10-14.

| Del | Pris | Pr. md ved vores volumen |
| --- | --- | --- |
| Service Bus Basic | $0,05 pr. mio. operations | under $1 for alle miljøer. Ingen sessions og ingen duplicate detection |
| Service Bus Standard | base $0,013441/time (ca. $10/md). De første 13 mio. operations er inkluderet, derefter $0,80 pr. mio. De første 1.000 brokered connections er gratis | ca. $10 pr. namespace, **ca. $30 for tre** |
| Service Bus Premium | $0,9275/time pr. messaging unit | $677 pr. namespace, **ca. $2.031 for tre** |
| Consumer (iii) i API'et | ingen ny compute | $0. Holder processoren replikaen ude af idle-sats, er forskellen op til 0,5 vCPU × ($0,000034 − $0,000004)/s ≈ **$39/md pr. miljø**. Ikke målt |
| Consumer (ii) worker, 0,25 vCPU og 0,5 GiB | aktiv $0,000034/vCPU-s, idle $0,000004/vCPU-s, hukommelse $0,000004/GiB-s | `minReplicas: 1` ved idle-sats ≈ $8. KEDA fra nul ≈ $0,003 pr. aktivering (300 s cooldown), altså ≈ $9 ved 3.000 aktiveringer. Hele tiden aktiv ≈ $28 |
| Consumer (i) Flex Consumption, 512 MB | $0,000026/GB-s efter 100.000 GB-s og $0,40 pr. mio. executions efter 250.000 | 12.000 × 1 s (minimum) × 0,5 GB = 6.000 GB-s, altså $0. Én always-ready-instans koster ca. $5,3. Storage-kontoen er ikke beregnet |
| Storage Queue (alternativ) | $0,004 pr. 10.000 operations | få cent |

Container Apps' gratis grant (180.000 vCPU-s og 360.000 GiB-s pr. md, pr. subscription,
[billing](https://learn.microsoft.com/en-us/azure/container-apps/billing)) deles med API, web og router. Routeren alene
bruger cirka 657.000 vCPU-s/md (én replika med 0,25 vCPU), så grantet er brugt op. Idle-satsen gælder kun, når en
replika bruger under 0,01 vCPU og modtager under 1.000 bytes/s. Om en lyttende AMQP-forbindelse holder sig under den
grænse, er ikke målt.

**Samlet:** Standard med (iii) koster cirka $30/md for tre miljøer, eller op til cirka $150/md, hvis processoren
koster idle-satsen i alle tre miljøer (ikke målt). Med en worker eller Function koster det cirka $35-60/md. Premium
koster over $2.000/md.

## 8. Alternativer

- **Azure Storage Queues.** Den billigste løsning, med Entra RBAC og private endpoint på enhver storage-konto. Den har
  "Ordering guarantee: No", ingen automatisk dead-lettering (Functions bruger i stedet en poison-kø) og ingen
  duplicate detection. Til gengæld kan visibility timeout sættes pr. besked, så backoff er let
  ([sammenligning](https://learn.microsoft.com/en-us/azure/service-bus-messaging/service-bus-azure-and-service-bus-queues-compared-contrasted)).
  Rækkefølgeproblemet fra §1.2 består.
- **Durable Functions-entity pr. kontakt.** "A single entity runs operations serially", og en operation kan få et
  scheduled time ([entities](https://learn.microsoft.com/en-us/azure/azure-functions/durable/durable-functions-entities)).
  Det løser både rækkefølge og backoff uden at holde en lås. Prisen er Functions-hosting plus en storage-backend
  (Azure Storage eller Durable Task Scheduler), og orkestreringshistorikken gemmer input, altså PII, som skal purges.
  Det er den mest komplekse mulighed at bygge og at slette.
- **Container Apps event-driven jobs.** KEDA starter en job-execution, når der er beskeder, og den stopper igen.
  Repoet har en job-præcedens (`migrate.bicep`, AVM `app/job` 0.7.2). Jobs har ingen ingress, og hver execution er en
  container-start ([jobs](https://learn.microsoft.com/en-us/azure/container-apps/jobs)). Microsoft placerer "a
  continuously running service that processes messages from an Azure Service Bus queue" under apps, ikke jobs.
- **Inline med Service Bus kun efter fejl** (v4-formen med Service Bus i stedet for `failed_leads`). Latensen er
  lavest i normaldrift, men en senere inline-skrivning overhaler en retry i køen. Det er præcis v4's åbne spørgsmål 6.
- **Premium.** Private endpoint som Key Vault og Postgres, CMK og geo-replikering. Det koster $677/md pr. namespace og
  giver ingen funktionel forskel ved vores volumen.

## 9. Pakker og release-alder

Fra nuget.org, 2026-10-14. Der er intet tilføjet. Teamets grænse er 14 dage.

| Pakke | Seneste stabile | Udgivet | Alder | Inden for 14-dagesreglen? |
| --- | --- | --- | --- | --- |
| `Azure.Messaging.ServiceBus` | 7.21.0 | 2026-09-24 | 20 dage | ja |
| `Microsoft.Extensions.Azure` (DI-registrering med `DefaultAzureCredential`) | 1.14.1 | 2026-08-17 | 58 dage | ja |
| `Microsoft.Azure.Functions.Worker` | 2.52.0 | 2026-04-21 | 176 dage | ja |
| `Microsoft.Azure.Functions.Worker.Sdk` | 2.1.0 | 2026-07-23 | 83 dage | ja |
| `Microsoft.Azure.Functions.Worker.Extensions.ServiceBus` | 5.24.0 | 2025-09-26 | 383 dage | ja |
| `Microsoft.Azure.Functions.Worker.Extensions.DurableTask` | 1.19.2 | 2026-09-29 | 15 dage | ja |
| `Testcontainers.ServiceBus` | 4.16.0 | 2026-10-08 | 6 dage | **nej**. 4.14.0 (2026-08-14) matcher repoets `Testcontainers` 4.14.0 |
| `Azure.Storage.Queues` | 12.28.1 | 2026-10-06 | 8 dage | **nej**. 12.28.0 er fra 2026-09-30 (præcis 14 dage), 12.27.1 fra 2026-06-24 |
| `Sentry.Azure.Functions.Worker` | 5.16.3 | 2026-01-26 | 261 dage | ja, men 5.x mod repoets Sentry 6.9.0 |

`Azure.Identity` 1.21.0 er allerede i `apps/api/Directory.Packages.props`. Om `Azure.Messaging.ServiceBus` 7.21.0
kræver en `Azure.Core`-pin under central transitive pinning, er uverificeret.

## Muligheder

Prisen er pr. måned for dev, staging og prod tilsammen (§7). "Slettes samlet" henviser til tabellen i §2.

| Mulighed | Evidens | Rækkefølge OK? | Ny tabel? | Pris/md | Slettes samlet? | Beslutning |
| --- | --- | --- | --- | --- | --- | --- |
| **S1** Standard, sessions, `ServiceBusSessionProcessor` i API'et | §1.2, §2 (iii), §3.2 | ja, med backoff i handleren | nej | ca. $30, risiko op til $39 pr. miljø ved tabt idle-sats (ikke målt) | ja: ét projekt, linjer, bicep og manuel sletning af namespace | |
| **S2** Standard, sessions, Container App-worker med KEDA | §2 (ii), KEDA kræver Manage | ja, med backoff i handleren | nej | ca. $40-60 | ja, plus host, Dockerfile, bicep-fil og workflow | |
| **S3** Standard, sessions, Function på Flex Consumption | §2 (i), Flex-siden | ja, med backoff i handleren. Ingen retry policy for Service Bus | nej | ca. $30-50 inkl. storage | ja, plus Functions-projekt, plan, storage, subnet og zip-workflow | |
| **S4** Standard, sessions, Function på Container Apps | §2 (i), kræver ingress og storage | ja, med backoff i handleren | nej | ca. $40-60 | ja, plus Functions-projekt, storage, bicep-fil og workflow | |
| **S5** Basic med en af consumerne | sessions og duplicate detection mangler | nej | nej | under $1 plus consumer | som den valgte consumer | |
| **S6** Premium, sessions og private endpoint | §1.2, §6.2 | ja | nej | ca. $2.031 plus consumer | som den valgte consumer | |
| **S7** Storage Queue med en consumer | "Ordering guarantee: No" | nej | nej | få cent plus consumer | som den valgte consumer | |
| **S8** Durable Functions-entity pr. kontakt | entities kører serielt | ja | nej i Postgres, men historik i Storage eller DTS | ikke beregnet | nej, flest dele | |
| **S9** Inline med Service Bus kun efter fejl | [01, spm. 6](01-v4-hubspot-upload.md#åbne-spørgsmål) | nej | nej | ca. $30 | ja | |
| **C** (plan.md) inline best-effort | [plan.md:66](plan.md) | ja, men en 409 ved search-lag går tabt | nej | $0 | ja | |
| **D** (plan.md) outbox i `platform` | §4 | afsenderen skal selv ordne | ja | $0 ekstra | nej: migration og RLS-matricer | |
| **E** (plan.md) failed-lead-tabel og cron | [01 §6](01-v4-hubspot-upload.md#6-fejladfærd) | nej, v4's spm. 6 | ja | $0 ekstra | nej: migration og cron | |

## Åbne spørgsmål

1. **X og ventevinduet.** Hvad skal `MaxDeliveryCount` være, og hvor længe skal handleren vente mellem forsøg? v4
   giver op efter 6 forsøg over cirka 1,5 time.
2. **Send fejler i requesten.** Er det acceptabelt, at skrivningen går tabt, når Service Bus ikke svarer inden for et
   kort budget (logget og rapporteret til Sentry)? Eller skal der være en fallback, inline eller outbox?
3. **Previews.** Skal hver preview have sin egen kø, skal previews dele dev's kø, eller skal uploaden være slået fra i
   previews?
4. **Adgang til DLQ'en.** Hvem får Data Receiver (peek) eller Data Owner (replay) i hvert miljø, også prod? Og hvor
   længe må en dead-lettered besked med PII ligge, før den purges? v4 sletter aldrig.
5. **Alarmer.** Er en Sentry Issue fra consumeren nok, eller skal der også være en Azure Monitor-alarm eller et
   periodisk DLQ-peek for brokerens egne dead-letters?
6. **409 på create.** Skal en 409 retryes med backoff, som v4's `pending`, eller må consumeren bruge id'et fra
   409-svaret til en direkte PATCH? Det sidste afviger fra "port logikken som den er".
7. **Dead-letter midt i sessionen.** Skal en dead-lettered skrivning stoppe de efterfølgende skrivninger i samme
   session? Fortsætter de, kan en delvis PATCH lave en ny kontakt, og et senere replay kan nedgradere
   `konverteringspunkt__c`.
8. **Identitet.** Skal API-identiteten have Sender og Receiver, så previews også kan læse
   køen? Eller skal consumeren have sin egen identitet? Det kræver en kørsel af `platform.bicep` med Owner. Og er
   Data Owner acceptabel, hvis en KEDA-regel eller Functions-scaling skal tælle præcist?
9. **Lokal udvikling.** Emulator i devcontaineren (2 GB, SQL Server-container), in-process stand-in i Development
   eller en egen kø i dev's namespace?
10. **Det custom event.** Skal `/events/v3/send` også gå gennem køen? Ved redelivery og replay sendes det to gange.
