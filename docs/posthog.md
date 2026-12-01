# PostHog

PostHog EU Cloud (`https://eu.posthog.com`) holds Finobo's product analytics, session replay
and feature flags. Events come from two places: the browser, through `posthog-js` in
`apps/web`, and the API, which captures the conversions itself. The API half is written up
in [`docs/api/shared/telemetry/analytics.md`](api/shared/telemetry/analytics.md). This page covers the project,
the web half and what to set up in PostHog.

## Project and configuration

There is one project: **Laaneberegner | Production** (id 284216, EU). The old loan calculator
(v4, `laaneberegner.finobo.dk`) and this app both send to it, in prod and beta alike, so the
traffic split between them compares like for like. Ingest goes through the reverse proxy at
`d.finobo.dk`.

The `environment` super property tells the traffic apart. The browser sets it from the host,
in `apps/web/src/lib/analytics/app-hosts.ts`:

| Host | `environment` |
| --- | --- |
| `app.finobo.dk` | `production` |
| `app.beta.finobo.dk` | `staging` |
| any other: localhost, the dev environment, a pull request preview | `local` |

The API stamps the same values from its environment name, except on dev, where it says
`development`. v4's own beta (`laaneberegner-beta.finobo.dk`) still reports `beta`, and `$host`
separates the two apps. The project's test-account filter keeps `environment = production`
only, so staging, dev and preview traffic stays out of an insight unless it turns that filter
off.

| Side | Settings | Set in | Without the token |
| --- | --- | --- | --- |
| `apps/web` | `VITE_POSTHOG_PROJECT_TOKEN`, and `VITE_POSTHOG_HOST` to override `https://d.finobo.dk` | the `build-args` of `publish-image.yml` for `web` in Azure, `apps/web/.env.local` locally; Vite inlines it at build time | the browser SDK never starts, and every capture is a no-op |
| `apps/api` | `Analytics:ProjectToken`, and `Analytics:Host` to override the same default | `appsettings.Development.json` locally, the Key Vault secret `Analytics--ProjectToken` in Azure | capture is off (`NullAnalyticsClient`) |

The project token is public by design: the web inlines it into the browser bundle, and v4
commits it in its source. It is the same in every environment, so the image bakes it and prod
can still run the image staging ran, by digest. An image built any other way, such as CI's
`web-image` job or a local `docker build`, carries no token and sends nothing.

## How the web side works

- **Events go through the managed reverse proxy at `d.finobo.dk`**, so ad blockers do not drop
  them. It must not be the app's own origin: a same-origin `/ingest` rewrite would forward the
  host-only session cookies (`finobo_at`, `finobo_rt`) to PostHog, and replay beacons would
  race refresh-token rotation. `ui_host` stays `https://eu.posthog.com`, so the toolbar
  works.
- **Autocapture and heatmaps are on** (PLAT-1068). Clicks, changes and submits arrive as
  `$autocapture`, and heatmaps record clicks, mouse movement and scroll depth. Pageviews are
  captured on route changes. Funnels and conversions still use the named events in
  `apps/web/src/lib/analytics/events.ts`, not autocaptured ones. Autocapture never sends an
  input's value, but it does send a clicked element's text.
- **Session replay is on, with `maskAllInputs`.** Inputs are masked by default; text is not.
- **Personal data carries `ph-no-capture`.** An element that renders a person's name, email,
  phone number or address gets the class (on the smallest element around it). Autocapture
  then sends no event or text from inside it, and replay masks its text
  (`maskTextSelector: '.ph-no-capture'`, with `blockClass` moved to rrweb's own `rr-block` so
  replay masks instead of blanking it).
- **Identify with the account id**, the `user.id` the API returns, after login, sign-up,
  reset and on every signed-in page. Email is a person property only.
- **Who captures what (D199).** The API captures every outcome: anything that changes state
  or that the API decides. Today that is `auth_signed_up`, `auth_logged_in`, the lead
  submissions, `onboarding_account_created`, the economic-check answers and the meeting
  booking events. The browser captures what only it can see: views, clicks, abandons, dwell
  time and steps. Each event comes from exactly one side, so never add a browser copy of an
  API event, not even for a while: it counts the outcome twice. Context only the browser
  knows travels to the API on the request, and the API puts it on the event, as the booking's
  `placement` does. The browser's distinct id and session id ride on every API call as headers
  ([`api/shared/telemetry/analytics.md`](api/shared/telemetry/analytics.md)), and the session id becomes the event's
  `$session_id`, which attaches it to the browser's session and replay. Server-side capture survives blocked
  scripts, a closed tab and a dropped mobile request, and it sees outcomes the browser never
  hears about. It does not get around consent: without the browser's distinct id the API
  captures nothing.

## Funnels to create in PostHog

**Auth:** `auth_signed_up`, then `auth_logged_in`.

**Onboarding:** `onboarding_lead_submitted_initial`, then `onboarding_lead_submitted_full`,
then `onboarding_account_created`, all from the API. The web onboarding adds
`calculator_step_completed`, keyed on the same id, both when a step is shown (`0_landing_view`
once per visit, then `<step>_view`, `3a_contact_view` and `4c_result`) and when it is left
(`<step>_completed` or `_skipped`, `1a_address_selected`, `1b_property_confirmed`,
`3a_contact_completed`, `3b_otp_sent`, `3c_otp_verified`). The ids and their `step_*`
properties are v4's, so a view-to-complete funnel compares the two flows; the map is in
`apps/web/src/features/onboarding/lib/step-events.ts`.

The onboarding route keeps the first-touch campaign before the index redirect drops the query,
and the browser registers it as session super properties (`register_for_session`) under the
URL's own names, as posthog-js does on v4: `utm_source`, `utm_medium`, `utm_campaign`, `utm_term`, `utm_content`, `gclid`,
`fbclid`, `ttclid` and `li_fat_id`, each only when the landing URL carried it. They go on at
init and after every `reset()`, beside `environment`, and last for the PostHog session, so a
later visit in the same browser is not tagged with an old campaign. Click ids reach PostHog under statistics
consent, as on v4; HubSpot still gets them only with marketing consent.

## Experiments

PostHog is the source of truth for flags and experiments, and marketing owns them there.
Reading a flag's value is what records the exposure; a payload read alone enrols nobody.

The one experiment is `platform-onboarding`, the split between v4 and this platform's
onboarding (PLAT-549). v4's server evaluates the flag on the visitor's first request and redirects the test arm to
`/onboarding` with two extra query params:

| Param | Value |
| ----- | ----- |
| `ph_distinct_id` | the PostHog distinct id v4 evaluated the flag for, at most 200 characters |
| `ph_variant` | the variant key it got |

The onboarding route reads both, keeps them in memory and redirects to the same URL without
them, so neither reaches `page_location` nor the lead's landing page
(`src/features/onboarding/lib/landing.ts`, `src/lib/analytics/experiment.ts`). Nothing more
happens before statistics consent. On consent, `posthog.init` starts with them as `bootstrap`,
so the visitor keeps v4's id, and the web reads the flag once, which sends the exposure
(`$feature_flag_called`). Consent withdrawn and given back on the same page resets PostHog with
the same bootstrap and sends the exposure again, so the exposure and the lead stay on one
person. A direct visit carries neither param and is outside the experiment: no bootstrap, no
exposure. A reload before consent loses the pair, and that visitor counts as a direct visit.

The API's events need no `$feature/platform-onboarding` property. The Experiment matches metric
events to the exposure by person, and the lead, economic-check and meeting events already carry
the browser's distinct id.

## Worth knowing

- **Statistics consent gates both halves.** The browser loads PostHog only after Cookie
  Information reports statistics consent, and sends the API its distinct id only then. The
  API captures a lead event only when that id arrives, keyed on it (D193), and an
  economic-check or meeting event the same way, so a declined visitor sends nothing from either
  side.
- **Staging grants consent itself.** `app.beta.finobo.dk` is behind the VPN, where Cookie
  Information cannot reach it, so the banner never answers. There statistics counts as granted
  unless the landing URL carries `?consent_statistics=false`. Marketing stays denied unless it
  carries `?consent_marketing=true`: staging loads the production GTM container, so a default
  grant would send test leads' personal data to it. The override lasts until a full reload
  (`apps/web/src/lib/analytics/cookie-information.ts`).
- **Lead events join the browser's funnel.** Both lead events carry the browser's distinct id,
  so a funnel can mix them with web steps. Once the visitor signs in, `identify` merges that
  id with the account id the account events use.
- **Either answer to the economic check completes the lead** (D194):
  `onboarding_lead_submitted_full` carries `accepted_economic_check`, and a funnel that wants
  acceptances only filters on it.
- **Privacy.** Ad tooling in GTM receives a visitor's name, email and phone only with
  marketing consent. PostHog EU belongs in the privacy policy.
