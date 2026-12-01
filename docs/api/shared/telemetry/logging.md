# Logging

Structured JSON on stdout, written by the built-in `Microsoft.Extensions.Logging`
JSON console formatter rather than Serilog: Container Apps ingests stdout into Log
Analytics, which is where the lines are queried, and the built-in formatter puts the
same shape there with one fewer dependency. Serilog gets added the day a concrete
sink needs it, not before. The same lines also go to Sentry through OpenTelemetry,
scrubbed and without their scopes ([`sentry/logs.md`](sentry/logs.md)).

```mermaid
flowchart LR
    Req["Request"] --> Proxy["Forwarded headers<br/>connection address resolved"]
    subgraph Log["Request log middleware"]
        direction LR
        Arrive["incoming request line"] --> Err["Error handler"]
        Err --> Ep["Rate limiter,<br/>then the endpoint"]
        Ep -- "returns, or throws" --> Err
        Err -- "status the client is sent" --> Done["request completed line"]
    end
    Proxy --> Arrive
    Done --> Out["JSON console formatter<br/>stdout"]
    Out --> LA[("Log Analytics")]
```

One middleware writes both lines: the arrival line, then a `Stopwatch` start, then
the rest of the pipeline in a `try`, then the completion line in the `finally` — so
a request that throws is still logged. The error handler sits inside it, which is
why the completion line carries the status the client received rather than the 200
the response still held while the exception travelled. The arrival line carries no client
address: an IP is personal data, and the message reaches Sentry as breadcrumb text, where no
rule recognises an IP. Both lines
are `Information`, so the `Test` environment, whose catch-all level is `None`, drops them.
Named categories in `appsettings.json` still win there, so their `Warning` and above is written. `/health` is the one path that does not get them
([below](#the-health-check)).

To read these lines in a deployed environment, use the `ApiLogs` workspace function
([`bicep/README.md`](../../../../bicep/README.md#reading-the-logs)).

## The fields

| Field | Meaning |
| ----- | ------- |
| `RequestId` | `HttpContext.TraceIdentifier`. On both lines, same value |
| `Method` | HTTP method. Arrival |
| `Url` | Path plus query string. Arrival |
| `Hostname` | `Request.Host`. Arrival |
| `StatusCode` | The status the client is sent. Completion |
| `ResponseTimeMs` | Elapsed time in milliseconds. Completion |
| `Path` | The request path. Failed `/health` check only |

On stdout, every line written during a request also carries its scopes: `SpanId` and `TraceId`
from the activity, then `ConnectionId`, `RequestPath` and `RequestId` from the host.
`AddPlatformLogging` sets `ActivityTrackingOptions` to `SpanId | TraceId`, because the
host default adds `ParentId`, which is all zeros on a request that arrives without a
`traceparent` header.

## The health check

The container's startup, readiness and liveness probes call `GET /health` every 10 and 30 seconds,
and two request-log lines per call would bury the requests. A 2xx answer writes
nothing. Any other status writes one `Warning`,
`health check failed {Path} {StatusCode} {ResponseTimeMs}`, with no caller fields. `HealthRoute.Matches` decides what counts as the probe, and the Sentry sampler uses it
too; the endpoint mapping uses `HealthRoute.Path`. It compares the exact path,
case-insensitively, so `/healthz` is logged like any other request. A `POST` or `HEAD` to
`/health` reaches the 404 fallback and is how the failure line can be seen locally. A
host whose database is down never gets that far: its startup check fails, and nothing
answers at all.

## What carries 4xx visibility

An expected client error raises no Issue, so the place a 4xx trend is visible is **a
structured warning line**: one per expected client error carrying `RequestId`,
`StatusCode`, `ErrorCode`, `Method`, `Path` and the message. It reaches Log Analytics
from stdout and Sentry's logs through the [scrubbing export](sentry/logs.md), so a 4xx
trend is a query over `ErrorCode` in either. Our own failures stay at `Error` and keep
their Sentry Issue.

Two fields are deliberately missing from that line. The **query string**, because it
is the part of the request line that carries caller-supplied values, and the path
alone is enough to group by. And **`details`**, because one of the payloads it carries in
production is a refreshed OTP challenge token, which is a credential; the other is the
password change's and reset's `passwordChanged` flag
([`errors.md`](../errors.md#details-is-absent-not-null)).

The rate limiter's rejection line is under the same constraint and drops one more
thing: it **never logs the partition key**, which is an IP, an account id or a phone
number, all personal data. See [`rate-limiting.md`](../rate-limiting.md).

## Levels, and the one API that sets them

The level is `Information` in every environment except `Test`, where it is `None`.

`appsettings.json` raises four noisy categories to `Warning`, beside
`Microsoft.AspNetCore`: `Microsoft.EntityFrameworkCore`, `System.Net.Http`, `Polly` and
`Sentry`. That removes EF Core's "Executed DbCommand" lines, the `HttpClient` start, send,
receive and end lines, and the SDK's "Event '…' queued." lines. It keeps Polly's retry
warnings. Measured on the Release build as Staging, startup went from 47 lines to 5, and
a 502 from a Raadtilbolig outage went from 22 lines to 7.

`Microsoft.AspNetCore.DataProtection` goes to `Error`, in `appsettings.json` and in the
Entra mail router's `EntraMailRouterLoggingStartup`, which sets its levels in code.
Authentication registers Data Protection, which warns at every start that its new key is
unencrypted and not persisted. Neither host protects anything with it, since every scheme
verifies its token without it, so the warnings go and its errors still show.

**Debug is opened for one category at a time, through configuration.** A named category
in `Logging:LogLevel` is more specific than the code's catch-all rule, so
`Logging__LogLevel__Microsoft.EntityFrameworkCore=Debug` on a revision brings back EF
Core's Debug lines (38 at startup, measured) and no other category's. `Default` cannot
do this: it is category-less like the code's rule, the code's rule is registered later,
and the later rule wins the tie. Measured: `"Default": "Debug"` in Development produced
no Debug lines at all.

**`Test` is a fourth environment name this platform defines**, in
`Api/PlatformEnvironments.cs`, beyond the three ASP.NET Core has. It exists
for exactly one reason: a suite that prints two request-log lines per assertion buries
the failures it is there to show. Both request-log lines are `Information`, so setting
that environment's catch-all to `None` drops them. It is not silent: the categories
`appsettings.json` names (`Microsoft.AspNetCore`, `Microsoft.EntityFrameworkCore`,
`System.Net.Http`, `Polly`, `Sentry`) keep `Warning` and above.

**Use `AddFilter`, not `SetMinimumLevel`.** `WebApplication.CreateBuilder` seeds a
catch-all filter rule at `Information`, and a matching rule beats the minimum level
outright — `SetMinimumLevel(LogLevel.None)` leaves `IsEnabled(Information)` true. A
rule added afterwards is the later of the two and wins, while configuration for a
*named* category stays more specific than either.

## Worth knowing

- `AddPlatformLogging` runs before `AddPlatformSentry`
  ([why](sentry/setup.md)).
- **These levels do not reach Sentry's breadcrumbs.** The SDK filters its own logger provider with a
  provider-specific rule that admits every level, and a provider rule beats every
  category rule in `Logging:LogLevel`: with `Microsoft.AspNetCore` at `Warning`, its
  `Information` lines still arrived as breadcrumbs. Breadcrumbs therefore have their own
  filter ([`sentry/pii-scrubber.md`](sentry/pii-scrubber.md#what-an-event-leaves-out)). The log export's provider has no
  rule of its own, so the levels here decide what reaches Sentry's logs.
- The request log sits **outside** the error handler and inside nothing else that
  can change a status. Reverse the two and every failed request logs the status the
  pipeline had before the handler rewrote it.
- `RequestId` is the join between a log line and a Sentry Issue: the SDK tags every
  event with the same `TraceIdentifier`, read out of the ASP.NET Core logging scope.
  `SentryPipelineTests` asserts the two match, since the SDK does half of it.
- **Headers are not logged at all**, so there is no deny-list to keep current against
  the next header worth hiding. `RequestLoggingTests` asserts no `authorization`,
  `cookie` or proxy-secret value appears in any recorded line.
- **Raadtilbolig lines carry codes, and only a failed address call carries the customer's data.**
  It logs its operation, the kind, the status, the issue paths and the query or slug the call is for,
  since only that value recreates the call ([logs](sentry/logs.md)). A call that answers writes no
  failure line. When live rates fail, the
  refinancing calculator logs one `Warning`, `Raadtilbolig rates unavailable, so the configured
  rate applies {Reason} {Status}`, and answers from the configured rate. It has no rate, amount
  or property value ([the provider](../../reference/raadtilbolig.md#switch-and-fallback-per-environment)).
- `System.Console` is banned in `src/` by `Microsoft.CodeAnalysis.BannedApiAnalyzers`
  (`src/BannedSymbols.txt`, wired in `src/Directory.Build.props`) — the C# form of the
  `console.*` ban in the `error-handling` skill. Console output is unstructured in Log
  Analytics and skips every redaction the logging pipeline applies. Test projects are
  deliberately out of scope.
- An `ILogger<T>` category is the type's full name. Moving a type to another
  namespace silently renames the category on every log line it writes, so a saved
  Log Analytics query or alert keyed on the old name stops matching, while build and
  suite stay green.
