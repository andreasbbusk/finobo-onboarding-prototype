# Rate limiting

Named fixed-window limits, opted into per route and counted per IP, per account or per phone proof. The
numbers live in [`RateLimits.cs`](../../../apps/api/src/FinoboPlatform.Api/Http/RateLimiting/RateLimits.cs)
as constants rather than configuration, because each one is a product decision with a
cost on one side and a lockout on the other — moving one should be an argued code
change and not a deployment setting. `CrossLanguageContractTests` pins the names, the
numbers, the windows and the keys in both directions, so a policy added to `RateLimits.All`
without a line in that pin fails too.

```mermaid
flowchart TD
    Req(("Request to a route<br/>that named a policy")) --> Ip["Stage 1, before the guards:<br/>ClientIpResolver"]
    Ip --> IpCheck{"Permits left for this IP?<br/>an IP policy's own limit,<br/>any other policy's per-IP limit"}
    IpCheck -- yes --> Guards["Auth guards"]
    Guards --> Kind{"Stage 2, after the guards:<br/>what the policy keys on"}
    Kind -- "client IP" --> Run["Endpoint runs"]
    Kind -- "account or phone proof" --> Check{"Permits left for<br/>this account or number?"}
    Check -- yes --> Run
    IpCheck -- no --> Rejected["OnRejected: Retry-After from the lease,<br/>one warning line, never the key"]
    Check -- no --> Rejected
    Rejected --> Envelope["429 written by ErrorEnvelope.WriteAsync<br/>code too_many_requests"]
```

Every bucket is the matched methods and route pattern plus the client: the IP in stage 1, the
account id or the proof's number in stage 2.

`AddPlatformRateLimiting` registers one policy per entry in `RateLimits.All`, each
one a fixed-window partition with `QueueLimit = 0` — a rejected caller is refused,
not parked on an open connection. `UsePlatformRateLimiting` is mounted after the
forwarded-header middleware, which is what makes the partition key the real caller
rather than the web tier's egress address, and inside `UsePlatformErrorHandling`,
so a throw in the limiter still leaves with an envelope.

## The policies

| Policy | Route | Limit | Window | Key | Per IP | What it protects |
| --- | --- | --- | --- | --- | --- | --- |
| `addressSearch` | `GET /address/search` | 60 | 1 min | IP | – | Autocomplete — fires per debounced keystroke |
| `addressEnrich` | `POST /address/enrich` | 15 | 1 min | IP | – | Address selection; every uncached call is a database write that lives 30 days |
| `createAccount` | `POST /onboarding/create-account` | 10 | 15 min | proof | 100 | Opening an onboarding registration — one mailed code per call |
| `onboardingCalculation` | `POST /onboarding/calculate` | 10 | 15 min | proof | 100 | Each call stores a case and can queue a HubSpot write |
| `economicCheck` | `POST /onboarding/economic-check` | 10 | 15 min | proof | 100 | A HubSpot write under an email the caller names |
| `otpSend` | `POST /otp/send` | 15 | 15 min | IP | – | The only bound on how many codes one IP can buy — nothing under it |
| `otpVerify` | `POST /otp/verify` | 30 | 15 min | IP | – | Outer bound over the in-process per-number attempt quota |
| `login` | `POST /auth/login` | 20 | 15 min | IP | – | Password brute force |
| `signup` | `POST /auth/signup`, `POST /auth/signup/invite` | 15 | 15 min | IP | – | Account-creation spam; each route its own bucket |
| `forgotPassword` | `POST /auth/forgot-password` | 5 | 15 min | IP | – | Email spam — the tightest limit |
| `confirmSignUp` | `POST /auth/signup/confirm` | 20 | 15 min | IP | – | Guessing the mailed registration code, over the flow's five-attempt cap |
| `confirmPasswordReset` | `POST /auth/forgot-password/confirm` | 20 | 15 min | IP | – | The same guess on the reset, over its per-flow five-attempt cap |
| `confirmAccount` | `POST /onboarding/confirm-account` | 20 | 15 min | proof | 200 | The same code on the onboarding route |
| `householdInviteResolve` | `GET /household/invite` | 60 | 1 min | IP | – | Public invite landing lookup — token in the query, not an email |
| `householdInviteSend` | `POST /household/invite` | 5 | 15 min | IP | – | Invite mail to any address the signed-in caller names — email spam |
| `verifyEmail` | `POST /auth/verify-email` | 5 | 15 min | IP | – | Re-mailing an open registration's code — email spam |
| `updateEmail` | `PATCH /auth/email` | 5 | 15 min | account | none | The other route that mails on a signed-in caller's behalf |
| `confirmEmailChange` | `POST /auth/email/confirm-current`, `POST /auth/email/confirm` | 20 | 15 min | account | none | Outer bound over the per-flow five-attempt cap |
| `updatePhone` | `PATCH /auth/phone` | 5 | 15 min | IP | – | Texting a code to a number on a signed-in caller's behalf |
| `confirmPhoneChange` | `POST /auth/phone/confirm` | 20 | 15 min | IP | – | Outer bound over the per-flow five-attempt cap |
| `submitLead` | `POST /onboarding/lead` | 5 | 1 min | IP | – | The initial lead, a public write into the CRM before any credential |
| `listBanks` | `GET /onboarding/banks` | 40 | 1 min | IP | – | The bank list, which a request can refresh from HubSpot |
| `estimateFixedExpenses` | `POST /onboarding/fixed-expenses-estimate` | 40 | 1 min | IP | – | Public because the expenses step comes before the phone check |
| `meetingSlots` | `GET /meetings/slots` | 40 | 1 min | IP | – | The meeting link's free times, read from the scheduler per request |
| `bookMeeting` | `POST /meetings/book` | 5 | 1 hour | proof | 50 | Writes into an adviser's calendar and mails from it |
| `refinancingCalculator` | `POST /calculators/refinancing` | 20 | 15 min | account | none | A call can cost a Raadtilbolig rate request (C10) |

**Key** is what the limit counts per. A policy keyed on the IP has no separate per-IP limit, since
its own limit already is one.

`updatePhone` is keyed on the client IP only, and the number is the caller's to choose, so a
signed-in caller can text any Danish number, limited only per IP. René accepted that risk
(2026-10-20, D190).

The spread from 5 to 60 is why registration only *defines* the policies and an
endpoint has to **name** one: a global limiter would apply a number chosen for one
endpoint to every other.

## Per-account and per-proof limits

On the IP, everyone behind one address shares a bucket: an office, the VPN in front of dev and
staging, a mobile network behind carrier-grade NAT. So where a route's guard establishes who is
calling, the limit counts per caller instead. `updateEmail`, `confirmEmailChange` and
`refinancingCalculator` are keyed on the signed-in account (`RateLimitKey.Account`), and
`createAccount`, `confirmAccount`, `onboardingCalculation`, `economicCheck` and `bookMeeting` on the
number the phone-verified proof carries (`RateLimitKey.PhoneVerifiedProof`). Counted per IP alone,
one proof could store cases and queue HubSpot writes until it expires. For `refinancingCalculator`
the cost follows the account too: 20 calculations a quarter hour hold one account to 20 Raadtilbolig
rate requests, from however many IPs it calls.

A new number buys a new proof, so a proof policy also has a limit per IP, ten times its own:
room for ten people in the same flow in the same window behind one address, and the most one
client gets however many numbers it holds. The account policies have none: they count per
account only, so one IP holding several accounts gets the limit once for each of them.

The `bookMeeting` limit is the only bound on how many meetings one verified number books, because the
booking's overlap guard is keyed on the email in the body and a caller can send a new one each time.
The limiter counts requests, not bookings: a `409` on a taken time, a `400` and a failed booking each
use one, so five leaves room for four failed attempts before the booking that succeeds.

The limiter runs before the guards, so it cannot see an account or a proof. The narrow keys are
therefore counted by a second instance of the same limiter, `UsePlatformAccountRateLimiting`,
mounted after `UsePlatformAuthorization`. Both instances register every policy name, since each
refuses an endpoint naming a policy it lacks. The first counts an IP policy at its own limit and
any other policy at its per-IP limit, or lets it through when it has none. The second counts the
account and proof policies and lets the IP policies through. Neither key reaches the rejection
line.

## Per-replica, deliberately

**Decision N7, René, 2026-08-21: per-replica limiting is accepted for Stage 1.**
Worth stating plainly, because the opposite is the natural assumption:
`Microsoft.AspNetCore.RateLimiting`, built in since .NET 7 on
`System.Threading.RateLimiting`, is **in-memory and per-process**. A shared store means
a third-party package or one of our own. So the effective ceiling is the limit times
the replica count. The API runs one replica in every environment (René, 2026-10-15), so
today the ceiling is the limit, apart from the moments a deploy or platform maintenance
runs two.

**There is no database floor under the OTP limits.** The per-number quota is two in-process
dictionaries of 5-minute and 24-hour counters, **per replica** ([`otp.md`](../modules/otp.md) has
the numbers). Any restart resets all of them, the 24-hour ones included, and that is accepted for now.

What the decision actually rests on: the HTTP limits carry deliberate NAT headroom,
because many users legitimately share one IP, so the numbers are approximate **by
design** and a replica multiplier breaks no *intended* guarantee. Redis in Stage 1
would put a stateful dependency in the request path, and its availability would become
the API's.

**Decision re-confirmed on the corrected premise, René, 2026-08-23: N7 stands for
Stage 1.** The topology is settled in slice 13 rather than bolted on now.

**Revisit when** any of these is true, and the first is the one that matters:

1. **`POST /otp/send` is reachable by real traffic.** It is the only limited endpoint
   whose failure mode is a bill rather than a slow page, and per-phone counting is no
   defence against SMS pumping, which varies the number. What stands between a script
   and the inMobile invoice is one per-IP, per-replica limit. Prod's web app has been public since D197 (2026-11-18): N7's owner should check whether any public route reaches `/otp/send` through the web server.
2. The API needs more than one replica.
3. Observed abuse on any endpoint.

The limiter is a policy seam: swapping the store later touches
`PlatformRateLimitingStartup` and not the endpoints. `IOtpAttemptStore` is the
equivalent seam for the per-number quotas.

## The per-number quota store, and the lock it needs

`InMemoryOtpAttemptStore` is the live OTP quota — two dictionaries of counters, one for
sends and one for verify attempts, keyed on the phone number and the window length.
[`otp.md`](../modules/otp.md) has what each counter allows, the order they are checked in, and
the risks accepted with them. It is registered as a **singleton**, because the counters *are* the state: scoped, every request would get an
empty store and no quota would ever be reached.

**Every read-modify-write is under one lock, and that is not decoration.** ASP.NET Core
serves requests in parallel, so two concurrent verifies over a plain dictionary would
each read the same count and write the same successor — one attempt charged instead of
two. That is the same defect PLAT-177 fixed in the database-backed version of this
counter, so it is a mistake this codebase has already made once. A single lock rather
than a `ConcurrentDictionary`, because the increment and the expiry sweep have to be one
atomic step, and the contention is a handful of onboarding requests.

Two boundary behaviours worth knowing before changing either:

- **An expired entry restarts its window rather than extending it**, and an increment
  sweeps out expired entries at most once a minute. The sweep is what stops a stream of
  one-off numbers growing the dictionaries without bound — there is no background eviction,
  so removing it turns the store into a leak that only shows up under real traffic. It is
  rationed because entries live 24 hours, and a full scan on every increment would cost
  quadratically as they pile up.
- **A window that expires exactly now is already gone.** `IsLive` is a strict
  comparison, so the boundary tick belongs to the next window, not the closing one.

## Worth knowing

- **A bucket is one route, not one policy.** The key carries the matched endpoint's
  HTTP methods and route pattern alongside the client, because a policy such as `confirmEmailChange` can sit on two
  routes and keying on the client alone would have halved what each route allows. Not
  `DisplayName` — relabelling an endpoint must not move an allowance — and not the
  request path, since a templated route would hand every id its own allowance.
  Anything that is not a `RouteEndpoint` falls back to one shared bucket.
- **The IP key is `ClientIpResolver`, not the connection address.** See
  [`client-ip.md`](client-ip.md); keyed on the connection, every real user would share
  the web tier's egress address.
- **The rejection writes the envelope directly** instead of throwing
  `TooManyRequestsException`. `ExceptionHandlerMiddleware` clears the response before a
  handler runs and would take the `Retry-After` header with it. The throwing version
  is the obvious thing to reach for, so a test pins the behaviour that rules it out:
  `RateLimitingTests.Loses_a_header_set_before_a_throw` sets `Retry-After` on a probe
  and throws, and asserts the header is gone from the 429 the handler wrote.
- **The rejection line never logs the key.** It is an IP, an account id or a phone
  number, all personal data.
  See [`logging.md`](telemetry/logging.md#what-carries-4xx-visibility) for what the line does
  carry.
