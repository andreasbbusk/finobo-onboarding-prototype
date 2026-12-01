# Alerts

Sentry alerts are created by hand in Sentry, not by code. Whoever creates one adds it to this
section.

A name says what to act on, as the Azure alert names in
[`bicep/naming-convention.md`](../../../../../bicep/naming-convention.md) do: the app it watches, then what
is wrong, with the direction for a threshold alert. For example `API: error rate high` or
`Web: uptime check failing`.

The web, the API and the router report to one Sentry project, `finobo-platform`, so an alert
filters on the app it is about. An error event's platform is `javascript` or `node` for the web and
`csharp` for the API and the router, and only the router's events carry the `service` tag
`entra-mail-router`. A span carries its app as `resource.service.name`, since Relay prefixes every
OTLP resource attribute.

Each alert names its environment. Production alerts post to the Teams channel `Platform Alerts`,
staging alerts to the muted `Platform Alerts Tests`, and dev and the previews have no alerts. The
metric monitors watch production only. `All monitors: notify Platform Alerts (production)` connects
only `API: 5xx share high` and `API: SMS sends high`, so only those two post to Teams. The p95
latency monitors and the failure-rate monitors, for Raadtilbolig, HubSpot, InMobile, Resend,
Microsoft Graph and Entra, connect to no Alert: a breach opens an issue in Sentry and posts nothing
to Teams. Slowness is looked at the next day, and a failure rate counts only the provider's 5xx,
timeouts and connection errors, which are not ours to fix. A failure that is ours raises an error
issue, which `API: error reported` posts.

A resolve posts nothing to Teams, since it is noise. Two patterns keep that so:

- The cron monitor Alerts trigger on "every event" and have an action filter that requires both "the
  issue is unassigned" and "the event's level is error or higher". Each failed, missed or timed-out
  check-in posts, at most once every 5 minutes per issue, until someone assigns the issue. A resolve
  is an activity with no event level, so the level filter blocks it. Without that filter, "every
  event" posts on the resolve too.
- `All monitors: notify Platform Alerts (production)` triggers on "a new issue is created" and "a
  resolved issue regresses", never "every event". A metric monitor makes one event when it breaches
  and none while it stays breached, so those two triggers cover each breach and never the resolve.

- Two Alerts cover an issue that is still assigned when a new episode starts, described under
  assigning an issue below. Each triggers on "a resolved issue regresses" and has one action filter
  group with logic "none", which fires only while every condition in it is false. So they post only
  while the issue is assigned, and never double the post an unassigned Alert already sends.

A new Alert made by hand copies the pattern of its kind: a cron monitor gets the cron pattern, and a
metric monitor connects to the monitors Alert. A new production cron monitor is also connected to
`API: cron job failing again while assigned (production)`.

| Alert | Environment | Watches | Fires when |
| ----- | ----------- | ------- | ---------- |
| `Web: error reported (production)` | production | error issues from `javascript` and `node` events, while no one is assigned | a new or regressed issue at once; a repeat at most once every 5 minutes per issue |
| `Web: error reported (staging)` | staging | the same | the same |
| `API: error reported (production)` | production | error issues from `csharp` events without a `service` tag, while no one is assigned | the same |
| `API: error reported (staging)` | staging | the same | the same |
| `Mail router: error reported (production)` | production | error issues tagged `service: entra-mail-router`, while no one is assigned | the same |
| `Mail router: error reported (staging)` | staging | the same | the same |
| `All apps: errors in latest release high (production)` | production | error issues in the environment's latest release | an issue whose latest event is in the latest release has more than 5 events within an hour, counted across releases; at most hourly per issue |
| `All apps: errors in latest release high (staging)` | staging | the same | the same |
| `API: p95 latency high (production)` | production | the API's request spans | p95 above 3 s over 15 minutes |
| `API: GET /address/search p95 latency high (production)` | production | that route's request spans | the same |
| `API: POST /address/enrich p95 latency high (production)` | production | that route's request spans | the same |
| `API: POST /meetings/book p95 latency high (production)` | production | that route's request spans | the same |
| `API: 5xx share high (production)` | production | the API's request spans | more than 1 % fail over 15 minutes: a 5xx or an unhandled exception, since a 4xx keeps status `ok` |
| `API: HubSpot failure rate high (production)` | production | the API's calls to `*.hubapi.com` | more than 25 % fail over 15 minutes: a 5xx, a timeout or a connection error, with 4xx responses left out |
| `API: Raadtilbolig failure rate high (production)` | production | the API's calls to `*.raadtilbolig.dk`, the token endpoint's included | the same |
| `API: InMobile failure rate high (production)` | production | the API's calls to `*.inmobile.com` | the same |
| `API and mail router: Resend failure rate high (production)` | production | the API's and the router's calls to `*.resend.com` | the same |
| `API: Microsoft Graph failure rate high (production)` | production | the API's calls to `*.microsoft.com` | the same |
| `API: Entra failure rate high (production)` | production | the API's calls to `*.ciamlogin.com`, Entra's native authentication | the same |
| `API: SMS sends high (production)` | production | the API's calls to InMobile, whose only call is a send | more than 500 in an hour |
| `API: cron job failing again while assigned (production)` | production | every production cron monitor, while the issue is assigned | the first failed, missed or timed-out check-in of a new episode; at most once every 5 minutes per issue |
| `API: assigned error came back (production)` | production | error issues from `csharp` events without a `service` tag, while the issue is assigned | the first event after someone resolved the issue; at most once every 5 minutes per issue |
| `API: bank list refresh missed or failed (production)` | production | cron monitor `bank-list-refresh`, the 05:00 run only | no check-in for 26 hours, a failed run, or a run still in progress after 8 minutes |
| `API: bank list refresh missed or failed (staging)` | staging | the same | the same |
| `API: meeting free times refresh missed or failed (production)` | production | cron monitor `meeting-free-times-refresh`, every run | no check-in for 20 minutes, a failed run, or a run still in progress past its runtime, 7 minutes with today's horizon |
| `API: meeting free times refresh missed or failed (staging)` | staging | the same | the same |
| `API: unclaimed case purge missed or failed (production)` | production | cron monitor `unclaimed-case-purge`, every run | no check-in for 26 hours, a failed run, or a run still in progress after 8 minutes |
| `API: unclaimed case purge missed or failed (staging)` | staging | the same | the same |
| `API: dead letter purge missed or failed (production)` | production | cron monitor `dead-letter-purge`, every run | no check-in for 26 hours, a failed run, or a run still in progress after 33 minutes |
| `API: dead letter purge missed or failed (staging)` | staging | the same | the same |

The code creates and updates each cron monitor: `SentryCronMonitor` sends the job's own schedule
with its check-ins. `bank-list-refresh` has a one-day interval with a two-hour margin, so a missed run
is 26 hours without a check-in. `unclaimed-case-purge` and `dead-letter-purge` have the same, counted from
the replica's start, since each runs when the API starts and then every 24 hours, so a deploy restarts the
cadence. `meeting-free-times-refresh` has a 15-minute interval with a 5-minute margin. Every job retries a
failed attempt after 30 seconds, 1 minute and 2 minutes through `JobRetry`, and checks in failed only once
every attempt failed. A free-times month is kept once any attempt kept a read of it, though its last
attempt lacks a consultant's calendar or throws, and raises an issue instead only when the fault is ours,
so the run checks in ok unless every attempt of a month threw. `JobRetry` runs the attempts, so in every
job a failure after the host's stop counts
as the stop. It also works out each runtime: every attempt at its deadlines, every wait, and a minute. An
attempt is HubSpot's read and a database call for the bank list, a database call for the
unclaimed case purge, one Service Bus call with the SDK's default retries for the dead-letter purge, and
every read to the horizon for the free times
([the free times refresh](../../../modules/meetings.md#the-free-times-refresh)). A database call counts Npgsql's
default 15-second wait for a connection and 30-second command timeout once, and a Service Bus call the SDK's
default deadlines once. That covers each call at its deadline, not a database or namespace slow on every
statement, receive or complete: a run that slow outlasts its runtime and is reported timed out. Sentry
counts each in whole minutes, so `SentryCronMonitor` rounds a part of a minute up. Each monitor's alerts
are made by hand, one per environment: staging's posts to `Platform Alerts Tests`, production's to `Platform Alerts`. Neither connects to
`All monitors: notify Platform Alerts (production)`, which has no environment filter. Only staging
and production check in: dev and its previews scale to zero, so their runs never come on schedule
and the monitor would report them missed. A run the host's stop cancels, as a deploy or restart does,
checks in as ok with its duration, so it is never reported timed out. A check-in creates a missing
monitor, so an alert can wait for the first one, but until it is made a failed run notifies no one. To
make an alert earlier, create the monitor through Sentry's API first, with the schedule the code sends;
each check-in then updates the monitor's schedule from the code, which stays its source. A monitor
reports nothing for an environment until that environment's first check-in, so one created early
cannot report a missed run before the deploy.

**Throttling is per issue**, so a repeat of one issue never holds back another issue's first
notification. A regressed issue waits only if that same issue notified in the last 5 minutes.

**Assigning an issue stops its error alerts.** They keep posting on each new event, so an issue
nobody has picked up is not missed, and stop once someone assigns it in Sentry or with the Teams
message's Assign button. That button needs a one-time "Link Identities" in Teams. Archiving
pauses them until the issue escalates. Each post is a new Teams message: Sentry's Teams
integration does not thread repeats.

**A new episode posts once, even if the issue is still assigned.** Sentry keeps the assignee
through a resolve and a regression, has no setting that clears it, and an Alert can only notify.
So after a resolve, the unassigned Alerts post a regression only while no one is assigned.
`API: cron job failing again while assigned (production)` and `API: assigned error came back
(production)` post it once when the issue is assigned. An episode of a cron monitor runs from the
first failed, missed or timed-out check-in until the ok check-in that resolves the issue, so two
failed runs in a row are one episode, and fail, ok, fail are two. An episode of an error issue
starts with its first event after someone resolved it, so resolve an error issue when you are done
with it: an assigned error issue left unresolved stays silent. The error Alert has the filters of
`API: error reported (production)`, each written negated, since a "none" group fires only when
every condition is false. There is no staging copy of either.

**The latest-release alert counts per issue.** A metric monitor rejects `release:latest`, so it is an
issue Alert with Sentry's latest-release filter, which takes the newest release seen in the alert's
environment. That holds only while the project's releases are not semver. Once at least one of its 3
newest releases and 3 of its 10 newest are semver, `package@version`, Sentry ranks them by version,
and a deployed release, the bare image tag, never counts as the latest. So nothing outside a
deployment names a semver release: a local run reports its entry assembly's name, and test hosts
send nothing ([worth knowing](setup.md#worth-knowing)). It fires when an issue whose latest event is in the
latest release has more than 5 events within an hour, counted across releases, so several issues
with a few events each never add up.

**An integration's 4xx is not a failure.** The failure-rate monitors leave out calls answered 4xx,
since an unknown address at Raadtilbolig or a refused refresh at Entra is an expected answer. A call
with no status code, a timeout or a connection error, still counts.

**A refused export is lost without a word.** If Sentry refuses an OTLP export, with a 4xx such as a
rejected key or with a 5xx, that batch of spans or log lines is dropped with no retry and no console
line. Errors travel through the SDK's own transport and still arrive unless Sentry refuses that too,
so the span-based monitors go quiet instead of firing.
