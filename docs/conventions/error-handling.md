# Error handling

The skill [`.agents/skills/error-handling/SKILL.md`](../../.agents/skills/error-handling/SKILL.md) is the short checklist; this page holds the reasoning.

The backend has **one** centralized capture pipeline, and so does the web app. Your job is to feed the right one correctly, not to reinvent it. The single decision on every failure is the same on both sides: **abort (throw), record-and-continue (capture), or just note (log)** — never *swallow*, and never write to the console.

| Editing | Read | Stack |
| --- | --- | --- |
| `apps/api/**` (`.cs`) | [Part 1 — .NET](#part-1--net-appsapi) | ASP.NET Core · `AppException` · `ILogger` · `Sentry.AspNetCore` |
| `apps/web/**` | [Part 3 — web](#part-3--web-appsweb) | TanStack Start · `@sentry/react` + `@sentry/node` |

---

# Part 1 — .NET (`apps/api`)

The deep reference is
[`docs/api/reference/cross-cutting.md`](../api/reference/cross-cutting.md);
the one-page orientations are
[`docs/api/shared/errors.md`](../api/shared/errors.md) and
[`sentry/README.md`](../api/shared/telemetry/sentry/README.md). Read this page for the
rule; read those for the reasoning and the measurements.

## The envelope and the codes are binding

The `{ error: { code, message, details? } }` envelope and the codes in
`packages/api-contracts/shared/errors.ts` are the contract, with `details`
deliberately dropped in some paths. Treat them as a contract, not a description:
`apps/web` branches on `error.code` and never on message text
(`apps/web/src/lib/api/action-result.ts`). The reasoning is in
[`docs/api/shared/errors.md`](../api/shared/errors.md).

```json
{ "error": { "code": "bad_request", "message": "…", "details": { } } }
```

Three paths emit it — `PlatformExceptionHandler`, the unmatched-route fallback in
`PlatformErrorHandlingStartup`, and the rate limiter — and all three go through the single
`ErrorEnvelope.WriteAsync`. **Do not write an error response by hand.** A second
spelling of a contract is a break that nothing fails on.

`details` is **absent, not null**, wherever a path drops it, and dropping it is the
intent: populating a 500 or a framework 4xx would put validation internals and
internal state in front of a caller. `ErrorEnvelopeTests.Omits_details_where_the_path_drops_it`
and its paired `Carries_details_where_the_path_keeps_it` assert both halves through
the same middleware, because "the response has no `details`" is equally satisfied by
a handler that never populated it.

**Adding a code is a contract change.** It lands in `ApiErrorCode`,
`ApiErrorCodes.WireValue` and `packages/api-contracts/shared/errors.ts` in the
same PR — `CrossLanguageContractTests` compares the whole set in both directions, so
a C# member with no TypeScript counterpart and a TypeScript code with no C# one both
fail the build.

## The typed exception hierarchy

`FinoboPlatform.Core/Errors/`. Each code has its own type, so a call site can be caught by *what
went wrong* rather than by inspecting a status. `AppException` is abstract on
purpose: an unclassified status/code pair would be a code the contract does not
carry.

| Throw this | Status | Wire code | `details` |
| --- | --- | --- | --- |
| `new BadRequestException(message, details?)` | 400 | `bad_request` | the only type that accepts one |
| `BadRequestException.FromRequestValidation(errors)` | 400 | `bad_request` | the issue list |
| `new SchemaValidationException(details)` | 400 | `validation_error` | the issue list |
| `new UnauthorizedException()` | 401 | `unauthorized` | none |
| `new ForbiddenException()` | 403 | `forbidden` | none |
| `new NotFoundException()` | 404 | `not_found` | none |
| `new ConflictException()` | 409 | `conflict` | none |
| `new TooManyRequestsException()` | 429 | `too_many_requests` | none |
| `new InternalErrorException(message, inner?)` | 500 | `internal_error` | none |
| `new BadGatewayException(message, inner?)` | 502 | `bad_gateway` | none |
| `new InProgressException(message?)` | 409 | `in_progress` | none — an earlier request on the same subject is still running; the caller retries unchanged |
| `new NotConfirmedException(message, inner?)` | 504 | `not_confirmed` | none — an upstream write may or may not exist; reaches Sentry |
| `new ServiceUnavailableException(message)` | 503 | `service_unavailable` | none — what the request needs is not there yet; the caller tries again later; no Issue: the thrower reports the cause itself, as the bank list refresh does |
| `new DailyLimitReachedException(message)` | 429 | `daily_limit_reached` | none — a cap counted over 24 hours is spent, so a short wait does not lift it; the OTP routes raise it per number |
| *anything else you throw* | 500 | `internal_error` | none — opaque, cause logged only |
| a 4xx `BadHttpRequestException` over a body System.Text.Json refused | its own | `bad_request` | keyed by JSON path, `Required` or `Invalid` |
| any other 4xx `BadHttpRequestException` | its own | `bad_request` | none — the framework's message |

`AppExceptionTests` pins the defaults and
`Leaves_details_absent_on_every_error_that_does_not_take_one`;
`ErrorEnvelopeTests.Reaches_every_contract_code` walks every code through the real
middleware and `Covers_every_code_the_contract_declares` fails if a code is added
without a row.

Two of these rows are easy to get wrong, and each has a reason written at the type:

- **The two 400s are the opposite way round from their names.** A request-schema
  failure is `bad_request`; `validation_error` is the belt-and-suspenders branch for
  a schema parse that reaches the handler from outside the framework's validation
  hook.
- **`TooManyRequestsException` is not what the rate limiter throws.** The limiter
  writes the envelope directly, because `ExceptionHandlerMiddleware` clears the
  response before a handler runs and would take `Retry-After` with it. Throw the
  type only when *your* code hits an upstream quota.

**In `FinoboPlatform.Core`, throwing is the only move you have.** `Core` references
no telemetry package at all — no `Sentry`, no logging abstractions — and
`Directory.Build.targets` fails the build with `FINOBO001` if it grows an
`Microsoft.AspNetCore.*` reference. That is deliberate: a domain service classifies
and throws; capturing and logging are the host's job, in `Api` or `Infrastructure`.

## 4xx versus 5xx → Sentry Issues

`FinoboPlatform.Api/Telemetry/Sentry/ExpectedClientErrorFilter.cs` is the seam. It is a
Sentry `IExceptionFilter`, and **`Filter` returns `true` to *suppress***.

| Exception | Issue? |
| --- | --- |
| `AppException` with `Status < 500` | **no** — expected client error |
| `ServiceUnavailableException` (503) | **no** — the failure behind it has already raised its own Issue |
| `BadGatewayException` with `IsProviderOutage` set | **no** — the provider's own outage, not ours to fix |
| 4xx `BadHttpRequestException` (malformed body, oversized payload) | **no** |
| `InternalErrorException`, `BadGatewayException` without `IsProviderOutage` | **yes** |
| Anything unclassified — a null deref, an Npgsql error, an `HttpRequestException` | **yes** |

Both branches are still logged. `PlatformExceptionHandler` writes the suppressed
ones at `Warning` with `RequestId`, `StatusCode`, `ErrorCode`, `Method`, `Path` and
the message, and our own failures at `Error` with the exception attached. That
warning line **is** 4xx visibility: a 4xx trend is a query grouped by `ErrorCode`, in
Log Analytics or Sentry's logs, never an Issue. `ClientErrorVisibilityTests` asserts the level,
the fields, and that the framework's own `Error`-with-stack-trace line for the same
exception is suppressed.

**Status hygiene is the part you control, and getting it wrong fails silently in
both directions.** Return a genuine bug as a 4xx `AppException` and it never reaches
Sentry — no Issue, no page, just a warning line nobody is watching. Raise an
expected condition as a 5xx and Issues fill with events that need no human, which
buries the ones that do. Nothing in the build catches either; the correct status on
the exception is what makes the filter work.

**`SentrySdk.CaptureException` will not get you a 4xx into Sentry.** Measured in
`SentryPipelineTests.Suppresses_a_deliberate_capture_of_a_client_error_too`: the SDK
applies exception filters inside the client, not only on the automatic path, so a
hand-written capture of an `AppException` under 500 is suppressed too. If a specific
4xx genuinely needs to reach Sentry, use `SentrySdk.CaptureMessage`, or query the
warning line in Log Analytics.

**An `ILogger.LogError` is not an Issue either.** `MinimumEventLevel` is
`LogLevel.None` in `PlatformSentryOptions`, so log lines become breadcrumbs and
nothing more — left at its default, every `LogError` would become an Issue and an
unhandled exception would arrive twice. `SentryPipelineTests.Pins_the_configuration_that_must_not_drift`
holds this, along with `SendDefaultPii` and `EnableLogs`.

## `System.Console` is banned by an analyzer, not by convention

`apps/api/src/BannedSymbols.txt` bans `T:System.Console`;
`apps/api/src/Directory.Build.props` wires
`Microsoft.CodeAnalysis.BannedApiAnalyzers` and, with `TreatWarningsAsErrors`,
`Console.WriteLine` **fails `dotnet build`**. You will not get past it, so do not
try to.

Use `ILogger`. The codebase writes log lines as source-generated
`[LoggerMessage]` partial methods (`PlatformExceptionHandler`,
`RequestLoggingMiddleware`, `PostHogAnalyticsClient`) — follow that shape.

Two reasons, both of which matter for Danish consumer-credit data: console output is
**unstructured** in Log Analytics, where every query is over fields; and it **skips
every redaction the logging pipeline applies**, which is a PII leak path.

The ban is scoped to `src/` deliberately — a banned-API list that fired in tests
would be worked around rather than obeyed, so test projects print freely. The two
console programs, `FinoboPlatform.Migrator` and the service-token CLI
`FinoboPlatform.Tools`, live **outside** `src/` in `apps/api/tools/` because printing
to a terminal is their job.

## PII / GDPR — the highest-risk part of this page

This is Danish consumer-credit data. Two mechanisms, and neither excuses the other.

**1. Nothing PII goes in `details`.** `details` is serialized into the response
*and* travels to Sentry. Use it for safe, structured context only — codes, field
names, opaque IDs — never names, CPR, addresses, phone numbers or financial figures.
The diagnostic cause goes in `innerException`, which reaches logs and Sentry and
never the envelope: the handler serializes only code, message and details
(`AppExceptionTests.Keeps_the_cause_off_the_envelope_fields`). The 4xx warning line
omits `details` for the same reason — the one payload that exists in production is a
challenge token.

**2. Everything outgoing is scrubbed, and scrubbing fails closed.**
`SentryPiiScrubber` is wired as `BeforeSend`, and `SentryTraceExporter` scrubs spans
as it exports them. The scrubber serializes the payload with the SDK's own writer,
walks the whole thing as JSON, and reads it back — generic over the entire payload
rather than section by section, because enumerating sections means a section
nobody thought of leaks silently. If
the walk throws, the payload is **dropped, not sent**
(`SentryPiiScrubberTests.Drops_the_payload_when_redaction_itself_fails`, paired with
`Keeps_the_payload_when_redaction_succeeds` so the first is evidence about failure
and not about a seam that refuses everything). `SendDefaultPii` is `false` and
assigned unconditionally, so configuration cannot turn it on.

**The scrubber is a backstop, not a licence.** `PiiRedaction` applies the rules in
`apps/api/pii-redaction.json`: key names (exact and substring, after normalizing
case and separators) and value patterns, applied to each string as given and
percent-decoded — email, CPR, `+45` phone, `key: value` secrets in prose, query values,
Postgres `Failing row contains (` and `DETAIL:` through the end of that string.

**Personal data may stay on an error event, for Sentry's 90 days; credentials, CPR numbers and IPs
never ship where a rule recognises them.** Each rule has a tier. The `always` tier — CPR, one-time
codes, passwords, tokens, API keys and other secrets, `Bearer` tokens, `Authorization`, cookies,
client IPs under a key — applies everywhere; the forms it misses, such as an IP in free text, are
listed as known limits in `docs/api/shared/telemetry/sentry/pii-scrubber.md`. The `personal` tier — email, phone,
address, names, money, Postgres error text — applies to breadcrumbs (an error event's too),
spans and logs, but not to an error event's own fields, which keep it to
debug the failure. `PiiRedaction.ScrubErrorEvent` is the error event's walk; `SentrySpanScrubber`
applies every rule to spans. The exact key `detail` is listed because
Npgsql puts the failing row on `PostgresException.Data["Detail"]`, and Sentry copies that
dictionary onto the event; dropping `InnerException` to avoid that is the wrong fix — SQLSTATE
belongs on the Issue, and every other repository uses the same wrap. A client whose request paths
carry an address or a contact id drops Sentry's handler and its factory loggers with
`HttpClientTelemetry.KeepUrlsOutOfTelemetry`, since no rule recognises one in a path, and marks
each such request with `UrlTemplate.Set`, because the trace records the call whatever its handlers.
A new PII field whose key nobody listed ships in the clear. So:
when you add a field that can hold personal data, add its key to `apps/api/pii-redaction.json`,
under `personal`, or `always` for a credential, a CPR number or an IP, **and** a case to
`apps/api/pii-redaction.cases.json`, in the same change. The one field left unlisted on purpose is
`QueryOrSlug` on Raadtilbolig's failure line (R7, [logs](../api/shared/telemetry/sentry/logs.md)). The cases file is the
scrubber's specification: the keys filtered everywhere, the keys filtered outside an error
event, the keys that survive, and payloads with their exact output in both contexts. An exact
output asserts both halves — the PII gone *and* the surrounding structure intact — because an event
stripped to nothing also satisfies "does not contain the email" and is useless in an
Issue. A new or changed rule pattern, in either tier, adds a case with its output in both
contexts and a long-input case to `apps/api/pii-redaction.cases.json` in the same PR: the cases pin
the scrubber's output, and the long input is the linear-time test beside each rule's one-second
match timeout.

**Do not turn `EnableLogs` on.** A `SentryLog`'s attributes cannot be enumerated, so
the redaction walk cannot reach them, and an unredactable channel is not one to open
over this data. Revisit only when the SDK exposes them.

## The decision table (C#)

| Situation | Do this |
| --- | --- |
| Cannot continue; maps to a client-facing status | `throw` the typed exception for that code — `new NotFoundException()`, `new ForbiddenException()`, `new BadRequestException(msg)` |
| Cannot continue; truly unexpected / a bug | `throw` — any exception. It becomes an opaque 500 and the filter lets it through to Sentry |
| An upstream provider failed (4xx to our call, unreadable body, not configured) | `throw new BadGatewayException(msg, ex)` — 502, and it pages deliberately. Cause in `innerException`, never in `details` |
| An upstream provider is down (5xx, timeout, no connection) | the same, with `IsProviderOutage = true` — 502, no Issue. Only Råd til Bolig's calls set it so far; HubSpot, Graph, Entra and Resend still throw unmarked 502s |
| A driver/EF/HTTP exception you cannot classify but want context on | `throw new InternalErrorException(msg, ex)` — never let the raw exception be the thing the client's 500 came from |
| **Can** continue; a best-effort side effect failed (email, SMS, analytics) | `catch`, then `SentrySdk.CaptureException(ex)` **and** an `ILogger` warning. `LogError` alone is not an Issue |
| You want a specific 4xx in Sentry | `CaptureException` will not do it — the filter suppresses it. `SentrySdk.CaptureMessage`, or query `ErrorCode` in Log Analytics |
| Expected condition worth a breadcrumb | an `ILogger` line at `Information`/`Warning` through a `[LoggerMessage]` partial |
| You are in `FinoboPlatform.Core` | throw. `Core` has no telemetry reference and must not grow one |
| You are about to write an error response yourself | don't — `ErrorEnvelope.WriteAsync` is the only writer |
| You need a code that does not exist | contract change: `ApiErrorCode` + `WireValue` + `packages/api-contracts/shared/errors.ts`, same PR |
| — | **Never** an empty `catch { }` or `catch (Exception) { }`; **never** `System.Console` — it fails the build |

## Pre-finalize checklist (.NET)

Run before reporting an error-touching C# task done:

- [ ] No `System.Console` anywhere under `apps/api/src`. A green build is the proof — and do not evade it by moving code out of `src/`.
- [ ] Every failure that maps to a client response throws an `AppException` subclass. A raw `throw` is reserved for genuine bugs.
- [ ] No swallowing `catch` — every catch rethrows, returns a typed result, or calls `SentrySdk.CaptureException` plus an `ILogger` line.
- [ ] No raw Npgsql / EF Core / `HttpClient` exception is the thing a client's 500 came from; it is wrapped in `InternalErrorException` or `BadGatewayException` with the cause as `innerException`.
- [ ] Status hygiene: a real bug is never returned as a 4xx (it would skip Sentry entirely); an expected condition is never a 5xx (it would page).
- [ ] No PII in `details` — it reaches both the client and Sentry. The cause goes in `innerException`.
- [ ] A new field that can hold personal data has its key in `apps/api/pii-redaction.json`, in the right tier, and a case in `apps/api/pii-redaction.cases.json`, in this change.
- [ ] A new error code lands in `ApiErrorCode`, `ApiErrorCodes.WireValue` and `packages/api-contracts/shared/errors.ts` together.
- [ ] No new hand-written error response — `ErrorEnvelope.WriteAsync` or nothing.
- [ ] The gates pass. **Run them from `apps/api`, never the repo root**: `global.json` is discovered by walking *up* from the working directory, so from the root the test-runner opt-in it carries goes unread and `dotnet test` fails or silently runs nothing.

```bash
# from apps/api
dotnet build FinoboPlatform.slnx     # warnings are errors — a warning fails this
dotnet test FinoboPlatform.slnx
dotnet format --verify-no-changes    # the lint equivalent
```

---

# Part 3 — web (`apps/web`)

`@sentry/react` in the browser (`sentry-browser.ts`, started from `__root.tsx`) and
`@sentry/node` on the server (`sentry-node.ts`, started in the `src/start.ts` request
middleware). A route error renders `ErrorFallback`, which calls
`Sentry.captureException`; caught-but-noteworthy cases call it themselves
(`refresh-session.ts`). `console.*` stays out for the same two reasons as on the
.NET side, and `pnpm lint` enforces it (`no-console` in
`@finobo/config-eslint/tanstack-start`). The client never talks to the database and never constructs an error envelope — it reads `error.code` off the
API response through `@finobo/api-contracts` and branches on the code, never on the
message (`apps/web/src/lib/api/action-result.ts`). Adding a branch for a code the backend
cannot emit, or emitting a code the client does not handle, is the failure that
`CrossLanguageContractTests` exists to catch.

## The web's PII scrubber

`packages/pii-redaction` reads the API's `apps/api/pii-redaction.json` and applies the same
tiers: `sentry-pii-scrubber.ts` wires `scrubErrorEvent` as `beforeSend` and `scrub` as
`beforeSendTransaction` in both SDKs, and a payload it cannot redact is dropped. Its Vitest suite
runs `apps/api/pii-redaction.cases.json`, which is what keeps it in agreement with the API. So a
rule must avoid what .NET and JavaScript read differently, listed in
[the scrubber's rules](../api/shared/telemetry/sentry/pii-scrubber.md#what-an-error-event-may-keep). Add no
web-only rules.

---

# Unchanged across both sides

The envelope shape, the codes and their statuses, the 4xx-out/5xx-in intent, `sendDefaultPii: false`, scrub-before-send, and **no PII in `details`**. `LogError` does not create a Sentry Issue on either side.
