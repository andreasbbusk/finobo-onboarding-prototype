# PLAT-596: MCP-adgang til den nye HubSpot-sandbox

## Nuværende opsætning

- Tokenet er en HubSpot private app-token / service key, som MCP-pakken læser som `PRIVATE_APP_ACCESS_TOKEN`.
- `.mcp.json:7-13` (`hubspot_sandbox`) og `:14-20` (`hubspot_prod`): `npx -y @hubspot/mcp-server@0.4.0`, env `${HUBSPOT_SANDBOX_SERVICE_KEY}` / `${HUBSPOT_PROD_PRIVATE_APP_TOKEN}`.
- `.cursor/mcp.json:6-21`: samme to servere, samme pin, syntaksen `${env:…}`.
- `.codex/config.toml:6-14`: samme to servere via `sh -c`, `env_vars = [...]`, samme pin.
- De tre configs er i sync. Der er ingen indholdsmæssig drift, kun den forventede syntaksforskel pr. agent.
- Værdien kommer fra `.devcontainer/.env.mcp` (gitignoret), som `.devcontainer/docker-compose.yml:75-85` læser via `env_file`. Skabelon: `.devcontainer/.env.mcp.example:23` (`HUBSPOT_SANDBOX_SERVICE_KEY`) og `:30` (`HUBSPOT_PROD_PRIVATE_APP_TOKEN`). Kommentaren `:20-22` lister sandbox-scopes. Der ændres kun ved container-genstart (`.agents/skills/hubspot/SKILL.md:36-38`).
- Begge variabler er sat i dette miljø (45 tegn hver, værdi ikke vist).
- Tilladelser: `.claude/settings.json:48` tillader alle `mcp__hubspot_sandbox__*`. Prod er kun læse-tilladt (`:49-52`) og skriveværktøjer er afvist (`:67-70`).
- Portal-id `149034365` står i `.agents/skills/hubspot/SKILL.md:16` og `:192`, og i `docs/hubspotSync/usage-audit.md:14,75,118,375`, `workflow-audit.md:11`, `deal-trace.md:57,143,450,2537,4957`.
- `docs/setup/local-configuration.md` nævner ikke HubSpot.
- **Status:** verificeret 2026-10-14 med læsekald, portal `149544227` (`SANDBOX`, kopi af prod oprettet 2026-10-14). Nøglen var først read-only, og René har samme dag tilføjet write-scopes og sat tidszonen; se [plan.md §5](plan.md#5-sandbox-forudsætninger).
- `@hubspot/mcp-server`: seneste version er `0.4.0`, udgivet 2025-06-18, dvs. langt ældre end 14 dage. Der er ingen nyere version at bumpe til. Pakken forventer en "private app access token"; README nævner ikke "service key", men skill'en bruger service key i sandboxen. Det virker uden problemer for nuværende `.env.mcp`-opsætning, så kind er ikke afgørende så længe tokenet er et bearer-token med de rette scopes.

## Hvad René skal gøre

1. I den nye sandbox: opret en service key (eller private app, hvis det foretrækkes) og notér portal-id'et.
2. Giv den disse scopes (se "Åbne spørgsmål" for dem der ikke er verificeret):
   - `crm.objects.contacts.read`, `crm.objects.contacts.write`
   - `crm.objects.companies.read`, `crm.objects.companies.write`
   - `crm.objects.deals.read`, `crm.objects.deals.write`
   - `crm.schemas.contacts.read`, `crm.schemas.contacts.write`
   - `crm.schemas.companies.read`, `crm.schemas.companies.write`
   - `crm.schemas.deals.read`, `crm.schemas.deals.write`
   - `crm.objects.owners.read` (meetings/kontakter får ejer)
   - `automation` (kun hvis workflow-værktøjerne skal bruges)
   - Til meetings (verificeret i HubSpots API-reference 2026-10-14, se `plan.md` afsnit 5):
     - `scheduler.meetings.meeting-link.read`: `GET /scheduler/2026-03/meetings/meeting-links/book/availability-page/{slug}`, `GET …/meeting-links/book/{slug}` og `GET /scheduler/2026-03/meetings/meeting-links`.
     - `POST /scheduler/2026-03/meetings/meeting-links/book` kræver ét af 24 write-scopes. `crm.objects.contacts.write` fra listen ovenfor er nok.
     - Meetings batch read (recovery-læsning) kræver `crm.objects.contacts.read`.
     - `analytics.behavioral_events.send`, kun hvis v4's custom event porteres (`/events/2026-03/send`, Professional).
     - Uverificeret: om `crm.objects.contacts.read` dækker `GET /crm/v4/objects/contacts/{id}/associations/meetings`. Bekræft med `hubspot-get-user-details`, som ekkoer scope-listen.
3. Kopiér værdien ind i `.devcontainer/.env.mcp` som `HUBSPOT_SANDBOX_SERVICE_KEY=...`. Prod-linjen røres ikke.
4. Genstart devcontaineren (docker-compose læser `env_file` ved start), og start derefter en ny agent-session. En genstart af agent-sessionen alene er ikke nok.
5. Tjek i sandboxen: Settings → Account Defaults (tidszone `Europe/Copenhagen`, valuta `DKK`; HubSpot sætter `US/Eastern` + `USD` som standard, `SKILL.md:186-190`), og opret subscription types, hvis de skal bruges (id'er er portal-specifikke).
6. Kør `hubspot-get-user-details` på `hubspot_sandbox` for at bekræfte hub id og scopes.

## Filændringer der skal laves

(Ikke udført.)

- `.agents/skills/hubspot/SKILL.md:16`: `149034365` → nyt sandbox-portal-id.
- `.agents/skills/hubspot/SKILL.md:192`: "Sandbox 149034365 holds all 319 production flows ..." → opdateres. Den nye sandbox har formentlig ikke workflow-kopien, medmindre den blev valgt ved oprettelsen. Skriv hvad den nye faktisk indeholder.
- `.agents/skills/hubspot/SKILL.md:181-196` (§6): tilføj en linje om, at 149034365 er slettet og erstattet af den nye sandbox med dato.
- `docs/hubspotSync/*.md`: de historiske henvisninger til `149034365` (se listen ovenfor) beskriver et snapshot fra 2026-08-04. Lad dem stå, eller tilføj en note i `docs/hubspotSync/usage-audit.md:375`, hvor sandbox-historikken står (der står allerede "created 2026-08-04 to replace 148653590 (deleted)").
- `.devcontainer/.env.mcp.example:20-22`: tilføj de scopes, der kræves til meetings/owners, hvis de bekræftes. Ellers ingen ændring.
- `.mcp.json`, `.cursor/mcp.json`, `.codex/config.toml`: ingen ændring (variabelnavne og pin er uændrede).

## Åbne spørgsmål

- Er det rigtigt, at `149034365` er det slettede portal-id? Det er den eneste sandbox i repoet. Kan det nye portal-id oplyses?
- Hvilke scopes kræves præcist til meetings? HubSpots dokumentation og `hubspot-get-user-details` skal bekræfte det, da det ikke kunne verificeres her.
- Kopierer den nye sandbox produktionsdata/workflows? Det kan kun vælges ved oprettelsen (`SKILL.md:182-184`).
- Skal nye custom properties (attribution, konverteringspunkt) oprettes i sandboxen, og hvilke egenskaber findes allerede? `hubspot-create-property` kræver `crm.schemas.*.write`.
- `npm view` viser `modified: 2026-10-13` på pakken, men ingen ny version. Det er kun metadata og ikke et bump-signal.
