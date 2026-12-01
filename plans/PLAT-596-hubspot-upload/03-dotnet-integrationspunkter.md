# PLAT-596 HubSpot-Upload: .NET-API'ets integrationspunkter

Kortlægning af `apps/api` på branchen `integration/PLAT-596-hubspot-upload` (skåret fra `origin/staging` 2026-10-14). Kun fakta og muligheder med evidens; designet er ikke valgt. Stier er relative til `apps/api/` medmindre andet står. Linjenumre er fra denne branch.

## 1. Modullayout og layering-reglen

`apps/api/AGENTS.md` fastslår fire kilde-projekter plus to værtsprogrammer. Reglen håndhæves af `MustNotReference` i hver csproj (fejlkode `FINOBO001`, `Directory.Build.targets`) og spejles af `tests/FinoboPlatform.UnitTests/Architecture/LayeringTests.cs`.

| Projekt | Må ikke referere | Reference til |
| --- | --- | --- |
| `FinoboPlatform.Core` | `Microsoft.AspNetCore`, `Microsoft.EntityFrameworkCore`, `Npgsql` (`FinoboPlatform.Core.csproj:10`) | kun `Microsoft.Extensions.Logging.Abstractions` |
| `FinoboPlatform.Infrastructure` | `Microsoft.AspNetCore`, `FinoboPlatform.Email` (`FinoboPlatform.Infrastructure.csproj:11`) | Core |
| `FinoboPlatform.Email` | `FinoboPlatform.Api`, `FinoboPlatform.Infrastructure`, EF, Npgsql (`FinoboPlatform.Email.csproj:12`) | Core |
| `FinoboPlatform.Api` | (intet) | Core, Email, Infrastructure |
| `FinoboPlatform.EntraMailRouter` | `FinoboPlatform.Api` (`...EntraMailRouter.csproj:7`) | Email, Infrastructure |

Regler der rammer et nyt modul:

- Hvert HTTP-modul er `Api/Modules/<Modul>/` (endpoints, routes, DTO'er, `*ModuleStartup.cs`) over `Core/Modules/<Modul>/` (service, porte). Moduler registreres én linje hver i `Api/Program.cs:39-45` (`builder.AddOtpModule()` osv.).
- Interfaces ligger i `Core/**/Interfaces/`; `git grep -n -E 'interface I[A-Z]' -- 'src/*.cs' ':!src/FinoboPlatform.Core/*'` skal give tomt (`AGENTS.md`, regel 3). Adapteren ligger i `Infrastructure/<Område>/` (Raadtilbolig, Sms) eller i et eget bibliotek (`FinoboPlatform.Email`).
- DI samles i `*Startup.cs`; moduler registrerer service som factory, fordi `ValidateOnBuild` ellers kræver porte der kun findes med connection string (`Api/Modules/Address/AddressModuleStartup.cs:20-25`, `docs/api/reference/cross-cutting.md`).
- Host-konstruktion kører under `dotnet build` (OpenAPI-generering, uden `ASPNETCORE_ENVIRONMENT`, altså som Production): et nyt moduls startup må ikke kaste, når HubSpot-nøglen mangler (`docs/api/reference/cross-cutting.md`, afsnittet "Host construction runs during `dotnet build`").

**Præcedens for et selvstændigt projekt:** `FinoboPlatform.Email` er et eget csproj med egen `MustNotReference`, eget `*Startup.cs` (`PlatformEmailStartup.AddPlatformEmail`), eget testmønster, og port-interfacet i `Core/Email/Interfaces`. Det kræver også linjer i `FinoboPlatform.slnx:6`, `Dockerfile:9` og `Dockerfile.entra-mail-router:8`, plus et testfacit i `LayeringTests.cs`.

**Præcedens for "reagerer på andre moduler i stedet for at blive kaldt":** ingen. `grep -rniE "Decorat|MediatR|INotification|IDomainEvent|Scrutor|EventHandler|IObserver" src` giver ingen hits. Den nærmeste form er `IAnalyticsClient` (`Core/Telemetry/Interfaces/IAnalyticsClient.cs`): en port Core ejer, som servicerne kalder direkte (`OtpService.cs:124`, `OnboardingService.cs:87,117`), fire-and-forget, med en null-implementation hvis token mangler (`Infrastructure/Telemetry/PostHog/PostHogAnalyticsStartup.cs:18-21`). Der er altså intet event-/hook-/decorator-lag; en HubSpot-upload skal enten kaldes fra tjenesterne som en port eller introducere noget nyt.

## 2. Hvor lead-data opstår i dag

```mermaid
flowchart LR
    Web["apps/web"] --> Send["POST /otp/send"]
    Web --> Verify["POST /otp/verify, optional lead"]
    Web --> Public["POST /calculators/multi-loan/public"]
    Web --> Create["POST /onboarding/create-account"]
    Web --> Econ["POST /onboarding/economic-check"]
    Web --> Confirm["POST /onboarding/confirm-account"]
    Verify --> V1["contact + attribution validated, then reduced to has_attribution"]
    Econ --> E1["result validated, only a PostHog event"]
    Create --> C1["person, property, goals, loans, contact, calculator run in Postgres"]
    Confirm --> F1["account linked, onboarding completed"]
```

| Øjeblik | Endpoint (fil) | Beskyttelse | Data til rådighed | Hvad der sker med den i dag |
| --- | --- | --- | --- | --- |
| OTP send | `POST /otp/send` (`Api/Modules/Otp/OtpEndpoints.cs:23`) | rate limit | telefon | SMS via `ISmsClient`; ingen lead |
| OTP verify | `POST /otp/verify` (`OtpEndpoints.cs:27,44-56`) | rate limit, challenge-cookie | kode; valgfri `lead`: `contact` (fornavn, efternavn, email, valgfri telefon, mindst ét samtykke, `ContactInput.cs`) og `attribution` (`utmSource/Medium/Campaign/Term/Content`, `gclid`, `fbclid`, `ttclid`, `hutk`, `Attribution.cs`) | Valideres fuldt, men `VerifyOtpLead.ToInitialLead()` (`VerifyOtpLead.cs:23`) reducerer til `InitialLead(bool HasAttribution)`; `OtpService.Record` (`OtpService.cs:117-131`) sender kun PostHog-eventet `onboarding_lead_submitted_initial`. Resten kasseres (`docs/api/modules/otp.md:92`) |
| Offentlig beregner | `POST /calculators/multi-loan/public` (`CalculatorsEndpoints.cs`) | proof-cookie, rate limit | ejendomsværdi, lån | ren beregning, ingen persistens ("this route cannot persist") |
| Onboarding create | `POST /onboarding/create-account` (`OnboardingEndpoints.cs:22-25,43-65`) | proof-cookie; telefon i proof skal matche `contact.Phone` | ejendom (adresse, postnr, by, BBR, værdi), mål, lån, kontakt med telefon og samtykker | `OnboardingService.CreateAccountAsync` (`OnboardingService.cs:41-59`) skriver person/ejendom/lån/kontakt i Postgres, kører beregner og starter registrering. Ingen attribution i `CreateAccountRequest` |
| Økonomisk check | `POST /onboarding/economic-check` (`OnboardingEndpoints.cs:37-39,98-110`) | proof-cookie | `AcceptEconomicCheckRequest.Result` (`MultiLoanResult`: månedlig/årlig besparelse, gældsreduktion, fri friværdi, betalinger, AI-narrativer) | Kun `proof.Proof.Phone` sendes videre; `OnboardingService.AcceptEconomicCheck` (`OnboardingService.cs:111-128`) rejser PostHog `onboarding_lead_submitted_full`. `Result` kasseres. Logbeskeden hedder stadig "full lead handoff failed" (`:231-235`) |
| Bekræft konto | `POST /onboarding/confirm-account` (`OnboardingEndpoints.cs:28-31`) | proof-cookie | flowId, kode | konto oprettes; PostHog `onboarding_account_created` (`OnboardingService.cs:87`) |
| Indlogget beregner | `POST /calculators/multi-loan` (`CalculatorsEndpoints.cs`) | session | person via login | persisterer kørsel |

Attribution i kodebasen (`grep -rniE "utm|attribution|np_partnership|konverteringspunkt"`):

- Webben fanger allerede `utm_source/medium/campaign/term/content`, `gclid`, `fbclid`, `ttclid`, `hutk` (`apps/web/src/features/onboarding/lib/onboarding-search.ts:12-20`, `OnboardingFlow.tsx:81-84`) og sender dem i `verifyOtpAction` (`apps/web/.../hooks/use-otp-step.ts:50-56`). Kontrakten er `attributionSchema` i `packages/api-contracts/src/onboarding/shared.ts:47-57`.
- `np_partnership_attr` og `konverteringspunkt` findes ikke i `apps/`, `packages/` eller `bicep/`. Kun `docs/hubspotSync/*` nævner `konverteringspunkt__c` (contact, deal, flere KEEP-workflows i `workflow-dependencies.md:139-144`).
- Attribution når altså API'et i dag, men kun ved OTP verify og kun hvis webben sender `lead`. Den når ikke `create-account`, `economic-check` eller Postgres.
- Der findes ingen møde-, booking- eller slot-kode i `src/` (`grep -rniE "meeting|booking|slot"` rammer kun en ikke-relateret linje i `PlatformConnection.cs`). PLAT-542/543/601 er ny API-overflade, ikke ændring af eksisterende.
- Webbens `?test=true`-parameter (`onboarding-search.ts:21`) styrer kun en dev-fixture (`OnboardingFlow.tsx:70`); API'et kender ikke noget testlead-flag.

## 3. Eksisterende udgående integrationer

| Integration | Port (Core) | Adapter | HTTP-opsætning | Fejlmodel |
| --- | --- | --- | --- | --- |
| RådtilBolig | `IAddressProvider` | `Infrastructure/Raadtilbolig/RaadtilboligClient` over `RaadtilboligTransport` + `RaadtilboligAccessTokens` (Cognito-token som singleton) | Typed `HttpClient` + `AddResilienceHandler` med retry (kun sikre metoder, 429 undtaget) og attempt-timeout; `HttpClient.Timeout` er total deadline (`RaadtilboligStartup.cs:45-50,59-87`) | Transporten ejer catch; kun `RaadtilboligException` forlader HTTP-laget (`RaadtilboligTransport.cs:8-12,35-38`), mappes til `AddressProviderResult`; en udeblivende konfiguration giver 502, ikke host-nedbrud (`RaadtilboligStartup.cs:16-19`) |
| inMobile SMS | `ISmsClient` | `Infrastructure/Sms/InMobileSmsClient` | Navngiven klient + `AddTypedClient`; `Timeout` 8 s; ingen retry (`SmsStartup.cs:40-42`, `InMobileOptions.cs:80`) | Kaster ikke: returnerer `SmsDelivery` med årsagstoken; adapteren logger status uden modtager (`InMobileSmsClient.cs:41-55,63-79`) |
| Resend mail | `IEmailClient` | `FinoboPlatform.Email/ResendEmailClient` (Resend-SDK) | `AddResend(...).ConfigureHttpClient(Timeout 8 s)` (`PlatformEmailStartup.cs:34-35`) | Klassificerer SDK-exceptions; scoped klient |
| PostHog | `IAnalyticsClient` | `PostHogAnalyticsClient` | SDK, `FlushAt = 1` | Sluger alle fejl til log (`PostHogAnalyticsClient.cs:35-47`) |
| Entra mail router | (eget værtsprogram) | `FinoboPlatform.EntraMailRouter` | separat Container App | se afsnit 4 |

Fælles mønstre, relevante for en HubSpot-klient:

- Options-klasse med `SectionName`, bundet i modulets `*ModuleStartup.cs` (`OtpModuleStartup.cs:196-203`, `AddressModuleStartup.cs:28-34`). `IsConfigured` er "alt eller intet" (`InMobileOptions.cs:92`, `RaadtilboligOptions.cs:61`).
- Tre klienttilstande valgt én gang ved opstart: rigtig, `Logging*` (kun Development/Test via `PlatformEnvironments.LogsInsteadOfSending`, `Api/PlatformEnvironments.cs:13-18`) og `Unconfigured*` der fejler lukket (`SmsStartup.cs:26-31`, `PlatformEmailStartup.cs:20-25`). Staging er udtrykkeligt "nej" til log-i-stedet.
- Delt HTTP-hjælp: `Infrastructure/Http/HttpClientAddress`, `HttpRetryConfiguration.RequireRetryCountPollyAccepts` (Polly afviser 0 retries), `TransientHttpFailure`.
- Logning: ingen PII i logskabeloner; ILogger-linjer når Sentry som breadcrumb-tekst uden nøgle-baseret scrub (hukommelsesnotat, `docs/api/shared/telemetry/sentry/README.md`). Et HubSpot-payload med navn/email/telefon må ikke logges.
- Hemmeligheder: `appsettings` (ikke-hemmeligt) i `bicep/api.bicep:100-110` (`InMobile__Sender`, `Raadtilbolig__CognitoClientId`, `Raadtilbolig__CognitoTokenUrl`, `Resend__Senders__*`, `Sentry__Dsn`), hemmeligheder i Key Vault som `Section--Key` (`bicep/README.md:577-585`), som `PlatformConfigurationStartup` mapper til `Section:Key` via `AddAzureKeyVault` (vault er sidste konfigurationskilde). Navnene er pinned af `tests/FinoboPlatform.ContractTests/Architecture/VaultSecretNameTests.cs:27-38` (otte hemmeligheder; en ny kræver ændring der). Manglende ikke-påkrævede hemmeligheder deaktiverer kun feature'en; kun tre er påkrævet og fejler startup-probe (`bicep/README.md:588-600`). En hemmelighed skal være ægte eller fraværende, aldrig en placeholder (D111).
- Test-fakes: håndskrevne `Scripted*`/`Recording*` i `tests/FinoboPlatform.UnitTests/Support/Doubles/` og `ContractTests/Support/Doubles/` (`ScriptedSmsClient`, `RecordingAnalyticsClient`); HTTP-adaptere testes gennem den rigtige registrerede `HttpClient` med `RecordingHttpHandler` som primær handler (`RecordingHttpHandler.cs:7-10`), plus `RaadtilboligTestHost`. Modultests bygger deres egen host: `OtpApiHost` kalder `AddOtpModule()` og erstatter portene med `builder.Services.AddSingleton<ISmsClient>(sms)` osv. (`ContractTests/Support/Hosts/OtpApiHost.cs`). Lægges en ny afhængighed i `OtpService`s konstruktør, skal både `OtpModuleStartup.cs:187-193`-factory'en og `OtpApiHost` ændres.

## 4. Baggrundsbehandling

| Mekanisme | Findes? | Evidens |
| --- | --- | --- |
| `BackgroundService`, `Channel<T>`, kø, outbox-tabel | Nej | `grep -rnE "BackgroundService\|Channel<\|Outbox\|outbox" src tools tests` giver ingen produktionshits |
| `IHostedService` | Kun opstartstjek | `VaultBackedConfigurationStartupCheck`, `AccessTokenStartupCheck`, `ConnectedRoleStartupCheck` (`Api/Configuration`, `Api/Database`) |
| Fire-and-forget efter svar | Nej, bevidst | `docs/api/shared/service-tokens.md:56`: "A floating task is lost when its replica stops, and Container Apps stops replicas whenever it scales in; dev scales to zero." `last_used_at` awaites af den grund |
| Side-effekt inde i requesten med slugt fejl | Ja | `IAnalyticsClient.Capture` (synkron SDK-kø, `FlushAt = 1`), `AcceptEconomicCheck` med bred catch (`OnboardingService.cs:122-127`) |
| Separat Container App som "worker" | Ja, men til mail | `FinoboPlatform.EntraMailRouter` (`bicep/entra-mail-router.bicep`, `Dockerfile.entra-mail-router`) kaldes af Entra; det poller ikke |
| Container Apps Job | Ja, kun migrator | `bicep/migrate.bicep` (`Microsoft.App/jobs`), `tools/FinoboPlatform.Migrator` |
| Retry med fortsat udførelse efter svaret | Nej | Retries findes kun som Polly inden for en request (RådtilBolig, 1 forsøg) |

Replika-grænser der påvirker en baggrundsløsning: dev `minReplicas 0`, staging og prod 1; staging/prod `maxReplicas 10`, dev 4, preview 1 (`bicep/api.bicep:130-147`). Per-replika tilstand er accepteret (N7, rate limits; OTP-tællere; René 2026-09-24: én replika længe).

**Hvad en retry efter svaret ville kræve (ny tabel kræver Renés godkendelse):** en persistent kø/outbox (tabel i `platform`-skemaet med RLS-politik, migration i `tools/FinoboPlatform.Migrator/Sql/Schema/`, `PolicyMatrix`/`PolicylessTables`-matricer og scaffold-drift-gate for `PlatformDbContext.cs`/`Entities/`), plus en afsender (hosted service i API'et, eller job/worker). Uden tabel: kun inline-kald med timeout og bred catch (som PostHog/SMS), uden genforsøg efter svaret. Et alternativ uden ny Postgres-tabel er en eksternt hostet kø (fx Azure Storage Queue); intet sådant er i brug i dag.

## 5. Konfiguration pr. miljø

| Miljø | `ASPNETCORE_ENVIRONMENT` | API-hostnavn | Replikaer | Preview |
| --- | --- | --- | --- | --- |
| dev | `Development` (`bicep/modules/container-app.bicep:66-70`) | genereret (`custom-hostnames.bicep`) | 0-4 | PR-previews bruger dev; samme Key Vault og Sentry-miljø (`development`), egen database pr. preview |
| staging ("beta") | `Staging` | `api.beta.finobo.dk`, web `app.beta.finobo.dk` (PLAT-592, `custom-hostnames.bicep`) | 1-10 | nej |
| prod | `Production` | `api.finobo.dk`, `app.finobo.dk` | 1-10 | nej |

- Forskelle mellem miljøer udtrykkes via `appSettings` i `bicep/api.bicep:100-110`, per-miljø-kort (`entraCustomers[environmentName]`, `mailSenders` i `modules/shared-app-settings.bicep`, `customHostnames`) og vault-indholdet. Der er ingen feature-flag-mekanisme: `grep -rniE "FeatureManagement|feature flag"` i `src`/`bicep` giver intet. "Slået fra" udtrykkes som "hemmelighed mangler" (null-/`Unconfigured`-klient).
- Beta er `ASPNETCORE_ENVIRONMENT=Staging`, ikke et fjerde miljø; `PlatformEnvironments` kender kun `Test` ud over standardnavnene.
- Dev og alle previews deler ét vault (D181: "A preview shares dev's values"), så en dev-portalnøgle rammer alle previews; staging og prod har hvert sit vault. En "hvilken HubSpot-portal / er upload slået til"-indstilling falder naturligt i tre led: (a) en options-sektion `HubSpot` (ikke-hemmelig: slået til, portal-id, eventuelt base-URL) i `bicep/api.bicep` `appSettings`, pr. miljø; (b) `HubSpot--...` token som vault-hemmelighed (kræver ny linje i `VaultSecretNameTests` og `bicep/README.md`-tabellen); (c) null-klient som standard når token mangler, som SMS/PostHog.
- Portalfakta fra skillen `.agents/skills/hubspot/SKILL.md`: produktionsportal `144844872` (kun læse-token i repoet), sandbox `149034365`; "never point a write script at production" og dobbelt-vagt med `/account-info/v3/details`. Det gælder scripts, men det beskriver også den eneste skrivbare portal i dag. PLAT-602 (beta må ikke påvirke produktions-KPI'er) afgøres derfor af hvilken portal/nøgle staging får, ikke af miljønavnet i koden.

## 6. `hubspot_sync` service-token-formålet

- `ServiceTokenPurpose.HubspotSync` (`Core/ServiceTokens/ServiceTokenPurpose.cs:9-10`), tilladt af CHECK-constraint `service_token_purpose_chk` i `tools/FinoboPlatform.Migrator/Sql/Schema/20260909120000_revocation_floor_and_auth_flow.sql:65`, pinned af `ServiceTokenPurposeTests` ("a tidy-up that drops it fails here first").
- Hensigt: autentificere et indgående kald fra en ekstern part mod `.RequireServiceToken(purpose)` (`Api/Auth/AuthorizationConventions.cs:19`). Token = SHA-256 i `platform.service_token`, oprettet/tilbagekaldt kun via CLI `tools/FinoboPlatform.Tools` (`docs/api/shared/service-tokens.md`).
- Ingen endpoint kræver et token i dag (N9, `docs/decisions.md:73`: "stays, with no caller ... for a future HubSpot integration"). D137 droppede `/auth/magic-link`, hvis eneste kaller var en HubSpot-flow.
- Relevans for en ensrettet push: ingen. Et token autentificerer HubSpot (eller andre) *ind* mod API'et; uploaden går *ud* med HubSpots egen private-app-token. Formålet er først relevant for en senere tovejs-sync, hvor HubSpot kalder API'et.

## 7. Calculator-arbejde der ikke er på staging (PLAT-466)

`git diff --stat origin/staging...origin/integration/PLAT-466-calculator-engine -- apps/api`: 339 filer, +14.785/-2.337, 43 commits ud over staging.

| Område | Hvad der kun findes på PLAT-466-branchen |
| --- | --- |
| Motor | nyt projekt `src/FinoboPlatform.Calculator/` (Arithmetic, Refinancing med Inputs/Profiles/Selection/Summary/Conversion); `Core/CalculatorEngine/*` (inkl. `StubCalculatorEngine`, `MultiLoanResult`) slettet |
| Calculators-modul | `RefinancingCalculatorRequest` og responses, `Core/Modules/Calculators/Refinancing/*` (`RefinancingDirector`, `ExistingLoans`, `IMarketAssumptionsSource`), `CalculatorRunner`-ændringer; de gamle `MultiLoan*`-endpoints og Bruno-filer erstattes af "Refinancing calculator" |
| Onboarding | `OnboardingService` kalder `calculators.RunForPersonAsync(...)`; `GetResultAsync` returnerer `RefinancingFigures` i stedet for projektioner; `AcceptEconomicCheckRequest.Result` skifter type fra `MultiLoanResult` til `AcceptedCalculation`; `CreateAccountRequest` får `EstimatedValueSignal`-regel; `OnboardingLoan`/`LoanInput` ændres |
| Infrastruktur | `Infrastructure/Calculators/*` (markedsantagelser, zoner), RådtilBolig-satskald (`RateQuote*`, `RaadtilboligOptions`), `CalculatorRows`/`CalculatorRpc`, entitet `CalculatorResultRefinancing` (erstatter `CalculatorResultLoan`) |
| Skema | `20261005120000_property_value_real_sources.sql`, `20261005130000_refinancing_calculator_results.sql` |
| Andet | rate-limit-omlægning (`PlatformRateLimitingStartup.cs`, `RateLimitKey.cs`), `appsettings.json` får `Calculators:Refinancing:*`, `PlatformPipeline.cs`, `openapi.json` (±315 linjer) |

Berørt af branchen: `OnboardingService.cs`, `AcceptEconomicCheckRequest.cs`, `CreateAccountRequest.cs`, `OnboardingLoan`, `Core/Modules/Calculators/*`. **Ikke** berørt: `OtpService.cs`, `OtpEndpoints.cs`, `VerifyOtpLead.cs`, `Attribution.cs`, `InitialLead.cs`, `Core/Telemetry/*`, `Core/ServiceTokens/*` (ingen af dem i diff'et).

Afhængighed for en upload:

- Et lead uden beregning (OTP verify: kontakt + attribution) og møder (nye endpoints) rører ingen filer PLAT-466 ændrer.
- Et lead med beregningsresultat afhænger af branchen: på staging er resultatet en `MultiLoanResult` fra en stub-motor (`StubCalculatorEngine`, slettet på branchen), og `economic-check` kasserer det alligevel (`OnboardingService.cs:111-128`). Efter PLAT-466 er det en `AcceptedCalculation` / `RefinancingFigures`, og create-account gemmer kørslen i `calculator_result_refinancing`. En upload der bruger resultatfelter eller den gemte kørsel skal derfor bygges efter, eller på, PLAT-466's typer; tilknytningspunkterne `OnboardingService.AcceptEconomicCheck` og `CreateAccountAsync` er netop de metoder branchen redigerer (merge-konflikt-risiko).

## 8. Bruno og kontrakttests

- Bruno-samlingen (`bruno/`) og `openapi.json` dækker HTTP-overfladen. Skillen `api-bruno-sync` udløses af endpoint-, rute-, DTO- og guardændringer; en ren udgående integration uden nyt endpoint og uden ændring af eksisterende DTO'er rører hverken Bruno eller `openapi.json` (build regenererer `openapi.json`; `contracts-check` i CI gater drift, root `AGENTS.md`).
- Undtagelser: hvis `VerifyOtpLead`/`Attribution` får nye felter (fx `np_partnership_attr`), ændres `openapi.json`, `packages/api-contracts` (`attributionSchema`, `generated/`) og `bruno/Otp/Verify OTP.bru`. Møde-slots/book (PLAT-542/543) er nye endpoints og kræver kontrakt, Bruno-filer og kontrakttests.
- Kontrakttests er struktur-gates: `CrossLanguageContractTests` pinner PostHog-eventnavne, `VaultSecretNameTests` vault-navne, `LayeringTests` projektreglen.

## Muligheder for isolering

| # | Mulighed | Evidens | Fordele | Ulemper | Beslutning |
| --- | --- | --- | --- | --- | --- |
| A | Eget bibliotek `FinoboPlatform.HubSpotUpload` (som `FinoboPlatform.Email`), port i `Core`, kaldt fra services | `FinoboPlatform.Email.csproj:12`, `PlatformEmailStartup.cs`, `LayeringTests.cs` (Email-test), `FinoboPlatform.slnx:6`, `Dockerfile:9` | Slettes ved at fjerne ét projekt, én `AddX`-linje, én port; egen `MustNotReference`; ingen EF/HTTP i Core | Kaldestederne i `OtpService`/`OnboardingService` og deres factories og test-hosts ændres (`OtpModuleStartup.cs:187-193`, `OtpApiHost`); port-interface skal i Core (AGENTS regel 3); nyt projekt kræver slnx-, Dockerfile- og LayeringTests-linjer | |
| B | Mappe i eksisterende projekter: `Core/Modules/HubSpotUpload/` + `Infrastructure/HubSpot/` + `Api/Modules/HubSpotUpload/`, som `Raadtilbolig` | `Infrastructure/Raadtilbolig/*`, `AddressModuleStartup.cs`, `Program.cs:39-45` | Følger layout og `*ModuleStartup`-konvention; ingen nye csproj-/Dockerfile-ændringer | Spredt over tre projekter, så sletning er flere stier; ingen compile-tids-isolation | |
| C | Ensrettet port kaldt fra tjenesterne som i dag (`IAnalyticsClient`-formen): ét `IHubSpotUploader` med null-implementation, inline med timeout og bred catch, ingen retry efter svaret | `IAnalyticsClient.cs`, `PostHogAnalyticsStartup.cs:18-21`, `OnboardingService.cs:115-127`, `service-tokens.md:56` | Ingen ny tabel eller infrastruktur; deaktiveret = hemmelighed mangler; passer til "fire-and-forget må ikke kaste" | Fejlet upload mistes (ingen retry, ingen kø); forlænger request-tiden med HubSpot-latens; tæt på kaldestederne | |
| D | Genforsøg efter svaret via persistent kø: outbox-tabel i `platform` + afsender (hosted service i API'et, eller job/worker som `migrate.bicep` / `entra-mail-router.bicep`) | afsnit 4: ingen eksisterende mekanisme; replika-tal i `api.bicep:130-147` | Overlever replika-stop og HubSpot-udfald; kan afspille mod ny portal senere | Ny tabel (kræver Renés godkendelse), migration, RLS-matricer og scaffold-gate; mere kode der skal slettes; staging har 1 replika, dev scalerer til 0 | |

A og B kan kombineres med C eller D; C og D er ortogonale til A og B.

## Åbne spørgsmål

1. Hvilken HubSpot-portal og nøgle får staging/beta (PLAT-602)? Dev og previews deler vault (D181), så nøglen i dev-vaultet gælder alle previews. Er målet at beta *slet ikke* skriver, eller skriver til sandbox `149034365`?
2. Skal uploaden køre fra OTP verify (hvor kontakt og attribution allerede findes, men ingen adresse/lån), fra `create-account` (adresse og lån, men ingen attribution i `CreateAccountRequest`), eller fra begge? Attribution skal i så fald bæres videre (request-felt, eller et sted den må ligge i Postgres, hvilket kan kræve en tabel/kolonne).
3. Hvor kommer `np_partnership_attr` fra? Den findes ikke i web, kontrakt eller API; skal webben fange den som en ny query-parameter, og skal `attributionSchema` udvides (ændrer `openapi.json`, `packages/api-contracts` og `Verify OTP.bru`)?
4. `konverteringspunkt` efter booking (PLAT-600): hvilke værdier og hvilket objekt (contact/deal) i portalen (`docs/hubspotSync/workflow-dependencies.md:139-144` viser workflows der sætter det)? Møde/booking findes slet ikke i API'et endnu.
5. Må en mistet upload accepteres (mulighed C), eller kræver PLAT-601/booking at der genforsøges (D)? Hvad er acceptabel latens oven på OTP verify, som i dag er synkron og uden I/O (`OtpService.cs:53-57`)?
6. Er lead-uploaden afhængig af beregningsresultat? Hvis ja, skal den bygges efter PLAT-466 (afsnit 7), eller må første version sende lead uden beregning?
7. Samtykke: `ContactInput.Consents` kræver mindst ét samtykkevalg, men uploaden bør kun sende marketing-egenskaber ved `granted: true`; hvem afgør mapningen til HubSpots samtykkeegenskaber?
8. Ny hemmelighed kræver ændring af `VaultSecretNameTests`, `bicep/README.md`-tabellen og en manuel `az keyvault secret set` pr. miljø: accepteres det for en midlertidig løsning, eller læses nøglen fra miljøvariabel?
9. Hvor mange afhængigheder tåler `OtpService`/`OnboardingService` (konstruktørerne er primærkonstruktører med fem-ni parametre), og skal `Verify` (synkron, ingen I/O) gøres asynkron for at kunne kalde HubSpot?
