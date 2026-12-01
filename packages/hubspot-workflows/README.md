# HubSpot workflow custom code

## sgtmConversion.cjs

Sends one conversion to sGTM (`https://etskrrwe.finobo.dk/hs`). There is **one workflow per event** (guld, diamant, selvbook), and all three run the same code. The only line that differs is `EVENT_NAME` at the top.

### Why three workflows

Every conversion step is tracked on its own, so one lead can send guld, diamant and selvbook within a few minutes. HubSpot doesn't enroll a contact who is already in a workflow, so with a single workflow a fast second step would be dropped. That rule applies per workflow, so separate workflows can each take the contact at the same moment.

You set up the field mapping once: build one workflow, then **Clone** it twice. Cloning copies the custom code action with its inputs, outputs and the email branch.

### Workflow layout

```
Trigger: konverteringspunkt__c changes to one of this workflow's values
         re-enrollment: every time
  └─ Delay 30 minutes (same in all three workflows)
  └─ Custom code (EVENT_NAME = "guld" | "diamant" | "selvbook")
  └─ Branch on the code output sgtm_status
       ├─ failed → Internal notification to Mike
       └─ other  → Branch on leadscore_farve (Selvbook in prod)
                    ├─ unknown → In-app notification "CAPI sendt uden leadscore_farve (Selvbook)"
                    └─ other   → End
```

The delay gives HubSpot time to set `leadscore_farve` after lead scoring. While a contact is inside that delay, HubSpot will not start a second run of the same workflow (re-enrollment waits until the current enrollment finishes).

### Triggers

Trigger: **Property value changed** on the contact. Under "When property value changes to", pick Konverteringspunkt, **is equal to any of**, and the values below. Leave "Only start if" empty.

| Workflow | `EVENT_NAME` | Konverteringspunkt changes to (is equal to any of)                                                                                               |
| -------- | ------------ | ------------------------------------------------------------------------------------------------------------------------------------------------ |
| Guld     | `"guld"`     | `Omlægningsberegner_v5`, `Boligberegner_v2`, `Platform_Onboarding`                                                                               |
| Diamant  | `"diamant"`  | `Diamant: Omlægningsberegner_v5`, `Diamant: Boligberegner_v2`, `Diamant: Inbound`, `Diamant: Kom forrest i køen`, `Diamant: Platform_Onboarding` |
| Selvbook | `"selvbook"` | Contains any of `Diamant: Selvbook`, `selvbook`, `Selvbook` (prod). "Only start if": `cookie_consent_marketing` is true                          |

- **Filter on the changed value, not in "Only start if".** "Only start if" checks the contact's current value. If a lead moves on to Diamant before HubSpot evaluates the Guld enrollment, a filter there would skip Guld.
- **Use exact values, not "contains".** "Contains `beregner_v`" matched no contacts in HubSpot, and "contains book" would match `facebook`.
- **The platform onboarding (app.finobo.dk) writes `Platform_Onboarding`.** Once PLAT-979 ships, a yes to the economic check writes `Diamant: Platform_Onboarding`; until then that value never fires.
- **Selvbook is set up differently in prod** (read 2026-11-12, revision 40), and that is safe: no other value contains `selvbook`, and consent does not change between the trigger and the run the way `konverteringspunkt__c` can. The code checks marketing consent again either way.
- **A new calculator version needs a trigger update.** When the app writes `_v6`, add the new values to the Guld and Diamant triggers.

Other values, such as `facebook` or `Diamant: Facebook-meta …`, enroll in no workflow and send nothing.

### What the code checks

- **Marketing consent is required.** Only `cookie_consent_marketing = true` sends; otherwise `skipped_no_marketing_consent`. The payload's `consent` is `{ marketing: true, statistics }`, and `_ga` / `_ga_PK2HK1D1XV` are only sent with statistics consent. The calculator reads those choices from CookieInformation through `client/src/platform/consent`. CookieInformation, loaded by GTM, is the only consent platform. LinkedIn and OpenAI load only from GTM.
- **`EVENT_NAME` must be `guld`, `diamant` or `selvbook`.** A typo fails the run once (`failed`, so you get the email) without a POST or a retry.
- **The code never reads `konverteringspunkt__c`.** The workflow that runs decides the event: the Selvbook workflow sends `selvbook`, whatever the value is 30 minutes later. The value may have changed by the time the code runs (for example, the guld run starts after "Ja tak"), so it is not an input and the payload has no `conversion_point`.

### HubSpot setup

- **Runtime:** Node.js 24.x (Node 20 can no longer be edited after 17 November 2026)
- **Secrets:** none
- **Paste rule:** copy everything **except** the `module.exports = { … }` block at the bottom (for repo tests only). Keep `const axios = require("axios");` at the top; HubSpot rejects `require()` inside functions. After pasting, set `EVENT_NAME` for the workflow.
- **Entry point:** `exports.main = async (event) => { … }` returning `{ outputFields: { … } }`. Node 24 has no `callback` argument, and HubSpot does not read `event.outputFields = …`.
- **Outputs** (type: string, names must match exactly): `sgtm_status`, `http_status`, `event_sent`.

### Input mapping (variable name → contact property)

Every variable maps to the property with the **same internal name**. Check this list against the action; a wrong mapping (for example `ga` → `ga_session`) silently sends the wrong value.

| Group                 | Variables                                                                                     |
| --------------------- | --------------------------------------------------------------------------------------------- |
| Conversion            | `hs_object_id`, `hs_object_source_label`, `leadscore_farve`                                   |
| Consent               | `cookie_consent_marketing`, `cookie_consent_statistics`                                       |
| Contact (`user_data`) | `email`, `phone`, `mobilephone`, `firstname`, `lastname`, `address`, `city`, `zip`, `country` |
| Cookies               | `ga`, `ga_session`, `fbp`, `fbc`, `gcl_au`, `ttp`, `li_fat_id`, `np_partnership_attr`         |
| Click IDs             | `gclid`, `gclid__c`, `hs_google_click_id`, `fbclid`, `hs_facebook_click_id`, `ttclid`         |
| UTMs (calculator set) | `utm_source__c`, `utm_medium__c`, `utm_campaign__c`, `utm_content__c`                         |
| Pages                 | `landing_page`, `page_location`                                                               |
| Visit                 | `client_ip_address`, `client_user_agent`                                                      |

Required HubSpot properties: `cookie_consent_marketing` and `cookie_consent_statistics` (single checkbox), `client_ip_address` and `client_user_agent` (single-line text). `sgtm_highest_conversion` is no longer used.

### Payload

| Field                                                                 | Source                                                                                                                                                                                 |
| --------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `event_name`                                                          | `EVENT_NAME`                                                                                                                                                                           |
| `event_id`                                                            | `<hs_object_id>_<event>_<YYYY-MM-DD>` (UTC). Left out if `hs_object_id` is missing                                                                                                     |
| `timestamp_micros`                                                    | Run time in microseconds                                                                                                                                                               |
| `lead_source` | `laaneberegner` when `page_location` is on `laaneberegner(-beta).finobo.dk` or `app(.beta).finobo.dk`, else `hubspot_meetings` for the Selvbook workflow or a `MEETINGS` source label, else `other` |
| `consent`                                                             | `{ marketing: true, statistics }`                                                                                                                                                      |
| `_ga`, `_ga_PK2HK1D1XV`                                               | `ga`, `ga_session` (only with statistics consent)                                                                                                                                      |
| `_fbp`, `_fbc`, `_gcl_au`, `_ttp`, `li_fat_id`, `np_partnership_attr` | The cookie properties. `_fbc` is never built from `fbclid`                                                                                                                             |
| `gclid`                                                               | `gclid`, else `gclid__c`, else `hs_google_click_id`                                                                                                                                    |
| `fbclid`                                                              | `fbclid`, else `hs_facebook_click_id`                                                                                                                                                  |
| `ttclid`, `utm_*`                                                     | `ttclid`, `utm_*__c` (the Lead Ads `utm_*` set is not used)                                                                                                                            |
| `landing_page`, `page_location`                                       | As stored                                                                                                                                                                              |
| `ip`, `user_agent`                                                    | `client_ip_address`, `client_user_agent`. Left out when empty (e.g. direct bookings)                                                                                                   |
| `leadscore_farve`                                                     | Contact property of the same name, copied as stored. Left out when empty. Juan maps this to Meta `item_name` in sGTM                                                                   |
| `user_data`                                                           | Email, phone in E.164 (first valid of `phone` / `mobilephone`), name and address                                                                                                       |

The `event_id` is the same for the same contact, event and day, so sGTM and the ad platforms can drop a copy sent by a HubSpot retry. sGTM handles hashing. The calculator stores the IP address and user agent only with marketing consent.

### Statuses

| `sgtm_status`                  | Meaning                                                    |
| ------------------------------ | ---------------------------------------------------------- |
| `sent`                         | The event was sent                                         |
| `failed`                       | The POST failed, or `EVENT_NAME` is not a known conversion |
| `skipped_no_marketing_consent` | `cookie_consent_marketing` is not `true`                   |

### Errors and retries

HubSpot only retries a run that throws an axios error with status 429 or 5xx (for up to three days). It does not retry timeouts or network errors.

- **429, 5xx:** the action throws so HubSpot retries with the same `event_id`. A throw returns no output fields, so the email branch does not run on these — the retry handles it.
- **Timeouts and network errors:** the code tries once more after 0.5 seconds (6-second timeout per try). If the second try also fails: `sgtm_status: failed`, `http_status: error`, without throwing, so the email branch runs. Check the Stape logs for the `event_id`, since sGTM may have received the event and only answered slowly. If not, re-enroll the contact the same day (UTC) so the `event_id` matches.
- **Other 4xx:** `sgtm_status: failed` without throwing, so a bad request isn't resent.
- **No personal data in logs:** a thrown error carries only the message and status. A raw axios error would make HubSpot log the whole payload (email, name, address, IP).

### Testing

Use HubSpot's **Test action** on test contacts (first name `Test…`) with `cookie_consent_marketing = true`. To check that fast steps aren't dropped, set a test contact to `Omlægningsberegner_v5` and then to `Diamant: Omlægningsberegner_v5` a few seconds later: both the Guld and the Diamant workflow should enroll. Test events are real events in the Stape logs, so coordinate with the sGTM owner.

## posthogSelvbook.cjs

Posts **`conversion_selvbook`** to PostHog when a contact completes Selvbook booking. This is separate from sGTM and from the client click event **`selvbook_cta_clicked`**.

### Trigger

- **Property value changed** on the contact: Konverteringspunkt **is equal to** `Diamant: Selvbook`
- Re-enrollment: every time

### Prerequisites (before deploy)

1. Create contact property **`posthog_distinct_id`** (single-line text). The calculator writes it on lead submit when statistics consent is on (`X-PostHog-Distinct-Id` header).
2. Map **`posthog_distinct_id`** in the custom code action inputs (contact property → variable with the same name).

### HubSpot setup

- **Runtime:** Node.js 24.x
- **Paste rule:** same as sGTM — omit the bottom `module.exports` block used for repo tests
- **Outputs:** `posthog_status`, `http_status`, `event_sent` (strings)

### Input mapping

| Variable                    | Contact property                              |
| --------------------------- | --------------------------------------------- |
| `konverteringspunkt__c`     | `konverteringspunkt__c`                       |
| `posthog_distinct_id`       | `posthog_distinct_id`                         |
| `cookie_consent_statistics` | `cookie_consent_statistics`                   |
| `hs_object_id`              | Record ID (optional, for logs)                |
| `hs_object_source_label`    | `hs_object_source_label` (sets `lead_source`) |

### Statuses

| `posthog_status`                | Meaning                                   |
| ------------------------------- | ----------------------------------------- |
| `sent`                          | Event accepted by PostHog                 |
| `skipped_no_statistics_consent` | Statistics consent not true               |
| `skipped_no_distinct_id`        | Missing `posthog_distinct_id` on contact  |
| `skipped_not_selvbook`          | Konverteringspunkt did not match Selvbook |
| `failed`                        | HTTP error or timeout                     |

### Testing

Repo: `pnpm --filter @finobo/hubspot-workflows test`. In HubSpot, use **Test action** on a contact with `cookie_consent_statistics = true` and a test `posthog_distinct_id`.
