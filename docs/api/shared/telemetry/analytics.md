# Analytics (PostHog)

Server-side product events, captured against a distinct id. The names are a wire
contract with PostHog dashboards and funnels that already exist. A rename fails nothing and
populates nothing, so `CrossLanguageContractTests` pins the whole set and a rename has to be a
deliberate edit.

```mermaid
flowchart TD
    Module(("A module captures<br/>an AnalyticsEvent constant")) --> Port["IAnalyticsClient<br/>the port Core owns"]
    Port --> Token{"Analytics:ProjectToken<br/>configured?"}
    Token -- yes --> Real["PostHogAnalyticsClient<br/>stamps source and environment"]
    Token -- no --> Null["NullAnalyticsClient<br/>returns immediately"]
    Real --> Hog[/"PostHog, one request per capture"/]
    Null --> Nowhere["Nowhere: local development<br/>and the test suite emit nothing"]
```

The branch is taken once, at wiring time. `PlatformAnalyticsStartup` binds the `Analytics`
section, overwrites `Environment` with the host's lower-cased environment name, and hands the
options to the Infrastructure registration. That registration resolves `IAnalyticsClient` to
the adapter when a project token is present and to the null object when it is not. A call
site never branches, never sees the PostHog SDK, and never has a capture throw at it: the
adapter logs a failed call and swallows it, because analytics is a side effect of a request
that has already succeeded.

## The events

| Event | When it fires | Distinct id | Captured by |
| ----- | ------------- | ----------- | ----------- |
| `auth_signed_up` | a registration is confirmed: the mailed code came back and an account exists | account id | `Registration` |
| `auth_logged_in` | a password login returned a session, `method: password` | account id | `AuthService` |
| `onboarding_lead_submitted_initial` | the contact step's lead on `POST /onboarding/lead`, before the OTP step, with or without marketing consent | the browser's PostHog id (D193) | `InitialLeadEvent` |
| `onboarding_lead_submitted_full` | the full lead, when the economic check is answered either way (D194) | the browser's PostHog id (D193) | `OnboardingService` |
| `onboarding_account_created` | the account created at the end of onboarding registration | account id | `OnboardingService.ConfirmAccountAsync` |
| `calculator_economic_check_accepted` | the economic check answered yes, beside `onboarding_lead_submitted_full`, with `accepted: true` | the browser's PostHog id | `OnboardingService` |
| `calculator_economic_check_declined` | the economic check answered no, beside `onboarding_lead_submitted_full`, with `accepted: false` | the browser's PostHog id | `OnboardingService` |
| `calculator_meeting_booked` | `POST /meetings/book` booked the meeting, with the request's `placement` when it was sent; a retry answered already booked fires nothing | the browser's PostHog id | `MeetingsService` |
| `calculator_meeting_booking_failed` | `POST /meetings/book` ended without a confirmed meeting, with `placement` as above and `reason` the attempt's logged status: `rejected`, `failed`, `unknown` or `blocked`; `in_progress` and a caller who left fire nothing | the browser's PostHog id | `MeetingsService` |

The browser's PostHog ids travel as two request headers, not as body fields, so no endpoint
declares them and none passes them on. One function middleware in `apps/web/src/start.ts` sets
`x-finobo-posthog-distinct-id` and `x-finobo-posthog-session-id` on every server-function call,
only with statistics consent, and `configure-transport.ts` forwards both to the API.
`RequestAnalyticsStartup` reads them once per request into a scoped `RequestAnalyticsService`,
dropping a value sent twice or over 200 characters rather than refusing the request. A service that
captures for the browser takes `RequestAnalyticsService`, which holds the analytics client, and calls
`Capture(eventName, properties)`. Without a distinct id it captures nothing (D193). With a session id it adds `$session_id`, so the event attaches to the
browser's session and its replay.

`has_attribution` rides on `onboarding_lead_submitted_initial`, the one event that fires while
the wizard payload is still in hand. So does the campaign, in the shape of v4's
`conversion_guld`: each UTM parameter the payload carries (`utm_source`, `utm_medium`,
`utm_campaign`, `utm_term`, `utm_content`) as an event property, the same keys under `$set`,
and `$set_once` of `$initial_utm_source` and the rest. Without a UTM parameter neither `$set`
nor `$set_once` is sent. Reading the payload back later to stamp
`onboarding_account_created` would be a database call made for a side effect.

`apps/web` declares event names of its own, and they are not a second copy of this list. The
web carries events the backend never emits, and lacks `onboarding_account_created`, which only
the backend emits. The two sets overlap where a funnel has both a client leg and a server leg.

## Worth knowing

- **The interface lives in `Core`, the client in `Infrastructure`.** Recording that something
  happened is a domain concept, and PostHog is a vendor. The split lets an application
  service capture an event without `Core` referencing an SDK.
- **An unset project token disables capture silently.** That keeps local development and
  `dotnet test` out of the real project. It is a null object rather than a nullable
  dependency, because a call site that forgot the null check would throw in exactly those
  two environments.
- **The two stamped properties win over the caller's.** `AnalyticsProperties.WithOrigin`
  copies the caller's bag, then sets `source: api`, which separates these events from the web
  SDK's on the same funnel, and `environment`, the host's environment name lower-cased:
  `development`, `staging` or `production`. The browser reports the same values, except
  `local` on dev ([`docs/posthog.md`](../../../posthog.md)).
- **`FlushAt = 1`, so every capture leaves on its own.** Batching would lose the tail of a
  funnel whenever a replica is recycled, and the volume is a handful of events per
  onboarding. The client is an `IAsyncDisposable` singleton, so shutdown needs no flush.
- **The default ingest host is `https://d.finobo.dk`**, a Finobo reverse proxy rather than
  PostHog's own host. `Analytics:Host` overrides it.
