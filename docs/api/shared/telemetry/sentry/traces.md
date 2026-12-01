# Traces

The request spans of the API and the Entra mail router come from OpenTelemetry's ASP.NET Core
instrumentation and go to Sentry's OTLP traces endpoint through `SentryTraceExporter`, which scrubs
them on the batch export thread, so redaction never holds up a response. The Sentry SDK still owns
errors, because Sentry builds Issues only from its own error events, and in each host `UseOtlp()`
stops the SDK's own tracing and stamps each error event with the trace of the span that is current, so
an Issue links to its request's trace. A request's trace holds its own span and a child for each HTTP
call and database command it made ([outgoing calls](#outgoing-calls)).

```mermaid
flowchart LR
    Request["A request, an HTTP call<br/>or a command ends"] --> Span["Its span joins<br/>the export queue"]
    Span --> Scrub{"SentryTraceExporter,<br/>on the export thread:<br/>scrubbed?"}
    Scrub -->|"yes"| Send["Sent to the OTLP endpoint<br/>with environment and release"]
    Scrub -->|"no"| Drop["Dropped"]
```

Both hosts call `AddPlatformTracing` in `TracingStartup`, which sets the resource, the sampler and
the exporter from the resolved Sentry options, registers `NoIncomingTraceContext`, and adds
`TraceSampleRateProcessor`, which tags every span that starts its trace in the host with the
host's `TracesSampleRate` and every span with a local parent with its parent's rate. Each host adds
the ASP.NET Core instrumentation with its health filter, because `Infrastructure` may not reference
ASP.NET Core, and decides which requests continue a trace: the API in `PlatformSentryStartup`, the
router in `EntraMailRouterSentryStartup`.

| Setting | How |
| ------- | --- |
| Endpoint and auth | Derived from the DSN, as the SDK does: `{scheme}://{host}{path}/api/{project}/integration/otlp/v1/traces`, with `X-Sentry-Auth: sentry sentry_key={public key}`, on OTLP options the exporter owns. Without a DSN no exporter is added |
| Sampling | Parent-based over `TracesSampleRate`, so a request from the web keeps the decision of the trace it arrived in. The router continues no trace, so it always decides at `TracesSampleRate` |
| Sample rate on the span | `sentry.client_sample_rate`, which Sentry scales span counts by. `TraceSampleRateProcessor` in the shared setup gives every span that starts a trace in the process the host's `TracesSampleRate`: a request the host decided, which for the router is every request, a background job's call and a startup check. An API request that continues the web's trace takes the web's baggage `sentry-sample_rate` instead, since that is the probability its span was kept, and a web rate that is missing or outside (0, 1] leaves it unset. `TraceSampleRateProcessor` gives each HTTP call and database command its parent's rate, so a whole trace carries one rate |
| `/health` | Filtered out by each host's instrumentation, so a probe is never recorded |
| An incoming trace | In the API, `WebTracePropagator` reads `sentry-trace` and `baggage` through the SDK's `SentryPropagator`, and only when the request presents the proxy secret. The router reads no trace header, because Entra is its only caller. In both, `NoIncomingTraceContext` stops ASP.NET Core reading a `traceparent` |
| An outgoing call | An `HttpClient` call carries no trace header. An Azure SDK call, such as a token request to Microsoft's identity endpoints, Key Vault or Service Bus, still sends `traceparent`, the trace id with no baggage ([outgoing calls](#outgoing-calls)) |
| `service.name` | `finobo-api`, and `entra-mail-router` for the router |

**Only our web continues a trace.** Any other caller could force tracing with a sampled flag, which
costs quota, suppress it with an unsampled one, or scale Sentry's span counts with its rate. So a
request without the proxy secret starts a trace of its own at `TracesSampleRate`, whatever trace
headers it carries, and `sentry.client_sample_rate` is ours. In every Azure environment, previews
included, the web and the API read `TrustedProxy--Secret` from the environment's vault, and an API
revision without it fails its startup check ([client IP](../../client-ip.md)). Locally the API trusts the
web only when both set the same value, and the web sends the proxy secret only together with the client
IP it reads from `X-Real-IP` or `X-Forwarded-For`. Locally no proxy sets either header, so a request
the web sends without them starts a trace of its own instead of continuing the web's. A `sentry-trace` without the flag is not traced, where the SDK sampled it at
`TracesSampleRate`: OpenTelemetry has no deferred decision, so it reads as not sampled.

**The scrub is the same rule set.** `SentrySpanScrubber` applies the rules to the span's name, every
attribute and the status description: a sensitive key's value becomes `[Filtered]` and every string
is scrubbed, an array's element by element. A value of any other type is scrubbed as the text the
exporter would write, and numbers and booleans pass, as they do in an error event. The trace state is
cleared, because a caller's `tracestate` is free text. A span whose scrub throws is dropped and the
rest of the batch goes on, and so is a span with a repeated attribute key, because `SetTag` rewrites
only the first. The instrumentation sends the decoded path as `url.path`, so `%40` arrives as `@`.
**Query values never leave.** `url.query` is a query key, so the scrub passes it to
`PiiRedactionRules.ScrubQuery`, as an event's query string outside an error event ([query values](pii-scrubber.md#query-values)): every value becomes
`[Filtered]` and the names are scrubbed, because an address in a query matches no rule. It does so
whether or not the instrumentation's own `Redacted` replacement is on, which
`OTEL_DOTNET_EXPERIMENTAL_ASPNETCORE_DISABLE_URL_QUERY_REDACTION` turns off.

**Events and links never leave.** Their attributes are read-only, so the exporter cannot rewrite them,
and an exception event carries the exception's message. The base exporter reads both count limits
only from environment variables, so `SentryTraceExporter` sets `OTEL_SPAN_EVENT_COUNT_LIMIT` and
`OTEL_SPAN_LINK_COUNT_LIMIT` to `0` for the whole process just before it, over whatever the
environment said. Any later OTLP exporter in the process inherits them.

**Environment and release are span attributes.** Relay renames every OTLP resource attribute to
`resource.<key>` and maps only `deployment.environment` and `deployment.environment.name` back to the
environment, and nothing to the release, so the exporter writes `sentry.environment` and
`sentry.release` on every span after the scrub. `PlatformSentryOptions` resolves the release at
startup, because the SDK otherwise resolves it on the first event: `Sentry:Release`, then the
`SENTRY_RELEASE` variable, each passed over when empty or whitespace, then the entry assembly's
name, such as `FinoboPlatform.Api`. It never falls back to the SDK's `FinoboPlatform.Api@1.0.0+<sha>`,
a semver release, which would stop the latest-release alert firing ([alerts](alerts.md)).

`SentryTraceExportTests` drives all of this through the real pipeline against a capturing OTLP
handler, including the thread a scrub runs on; `SentrySpanScrubberTests` covers the name, the status
description, the query, the trace state, repeated keys and arrays. `EntraMailRouterTraceExportTests`
does the same for the router: a callout's span carries the router's own sample rate and starts its own
trace whatever `traceparent` or `sentry-trace` it carries, `/health` leaves no span, the Issue for a
code it could not mail carries
the span's trace, and neither the code nor the recipient ships.

## Outgoing calls

`AddPlatformTracing` adds `OutgoingCallTracing.AddPlatformOutgoingCalls` in both hosts, which records a
span per HTTP call and per database command, each with its duration, through the same exporter and
scrub. OpenTelemetry's HttpClient instrumentation covers every `HttpClient`, so Microsoft Graph,
HubSpot, Raadtilbolig and its token endpoint, InMobile, Resend, the router's included, and Entra's
native authentication all appear, and Npgsql's own `Npgsql` activity source covers every command, EF
Core's included. A call made outside a request, by a background job or a startup check, starts a trace
of its own at `TracesSampleRate` and carries that rate. The Sentry SDK's own envelope sends are left out by the
`X-Sentry-Auth` header they carry, since each would start a trace of its own.

| Span | Name | What it carries |
| ---- | ---- | --------------- |
| HTTP call | the method, such as `GET` | `http.request.method`, `server.address`, `url.full`, `url.template` where its caller set one, and `error.type` on a failure |
| Database command | `postgresql` | `db.query.text`, `db.system.name`, `db.namespace`, `server.address`, and `db.npgsql.data_source`, the connection string without its password |
| Connection opened | `CONNECT` and the database's name | the same, without `db.query.text` |

**A path that carries data no rule recognises ships as a template.** The runtime writes the escaped
path into `url.full` and replaces any query with `?*`, which the query value rule turns into
`?[Filtered]`; an email or a phone number in a path goes once decoded. An address or a contact id
would ship, and the HttpClient instrumentation listens below every handler, so removing one keeps
nothing out of a trace. So the caller marks such a request with `UrlTemplate.Set`, and the
instrumentation's enrich hook writes the template as `url.template` and puts it in `url.full` in
place of the path and the query. Raadtilbolig's transport sets `/v3/autocomplete/{query}` and
`/v3/bolig/{slug}`, and a HubSpot request with an id in its path sets `HubSpotRequest.PathTemplate`,
as `crm/v3/objects/contacts/{id}` does. The Entra directory client's Graph pipeline ends in
`AccountPathTemplateHandler`, which shows a call to one customer's account as `/v1.0/users/{id}`. The
meetings' Graph paths carry a consultant's id and stay as sent. A new client whose paths carry such
data sets a template too.

**SQL text ships, scrubbed like any string.** EF Core and the persistence seam pass every value as a
parameter, so `db.query.text` holds `@address` and never the address, and the literals in it are
constants of the code, such as `kind = 'password_reset'`. The rules still run over it, and the
`email` and `phone` keywords leave a parameter or a qualified email or phone column that stands
alone, so `p.email = @email` and `set email = excluded.email` ship as written, while
`email = 'jane@example.dk'` reads `email=[Filtered]`. A command that put a value in its text would
ship it wherever no rule recognises it.

**Sentry filters more after the export.** Its default server-side data scrubbing replaces a span
attribute's whole value when the value contains `auth`, in any case. So `url.full` for
`auth.raadtilbolig.dk` or an Entra `oauth2` path and `url.path` `/auth/refresh` arrive as
`[Filtered]`, and so does the description Sentry builds from `url.full`. It
does the same to a value holding `password`, `secret`, `passwd`, `apikey`, `credentials` or
`private_key`, and its documented list also covers keys holding those words, `auth` or `token`. A
span's name and `http.route` survive, but an HTTP call's name is only its method, so such a call
shows as `POST [Filtered]`. `[Filtered]` on such a span is Sentry's: this scrub keeps those values,
and `pii-redaction.cases.json` pins that.

SQL is the exception. The project's Security & Privacy settings list two Safe Fields,
`'db.query.text'` and `'db.query.text'.**`. A key that contains dots must be quoted in Sentry's
selector syntax: the unquoted `db.query.text` was tried first and changed nothing. Since 2026-11-20
about 10:20 UTC SQL arrives whole, including the `platform.person` SELECT and INSERT that name
`auth_user_id`, and the span description Sentry derives from it is kept too (the last `[Filtered]`
SQL span was 10:06:34 UTC, the first clear one 10:23 UTC). That is safe because this exporter's
scrub, in the paragraph above, still runs, and SQL carries parameters, not values.

The full list of Safe Fields is those two plus `cause`, `graphMessage`, `GraphMessage` and `Reason`,
added 2026-11-25. They carry Graph's message on consultant-side calls: the consultant sync issue's
`extra.cause`, the unanswered-calendar log line's `GraphMessage` and the free times refresh's
`Reason`. `graphMessage` no longer appears on an issue event, since the free times issue names only
faults that come with no Graph message, while `GraphMessage` on the unanswered-calendar warning still
carries it. Sentry's default scrubbing blanks a
whole value that contains `auth`, so a message naming `Authorization_RequestDenied` arrived as
`[Filtered]`. On a preview at 10:03 UTC that day, the same Graph 403 arrived whole in `cause` and
`Reason`, after arriving as `[Filtered]` at 09:40. Our own scrub still runs on these keys
project-wide. They are added by hand in Project Settings, Security & Privacy, Safe Fields, and are not
in the repo.

**An `HttpClient` call carries no trace header.** Three things would put one on it, and each is
turned off: `WebTracePropagator` injects nothing, though it still reads the web's `sentry-trace` and
`baggage`; `TracePropagationTargets` is empty, so Sentry's HTTP handler adds no `sentry-trace` or
`baggage`; and .NET's process-wide `DistributedContextPropagator.Current` is its own no-output
propagator, which a handler built after `AddPlatformTracing` writes `traceparent` through. Otherwise a
call made for a request that continues the web's trace would carry the web's trace id and its whole
`baggage` to HubSpot, Graph, Raadtilbolig and InMobile.

An Azure SDK call still sends `traceparent`, the trace id and the call's span id with no baggage,
because Azure.Core writes it itself: the token requests to Microsoft's identity endpoints, Key Vault
and Service Bus. So does a handler built before `AddPlatformTracing`, such as Key Vault's shared
transport, which keeps .NET's W3C propagator.

**`server.address` ships.** It names the host a call went to, so the personal `address` key pattern
passes the one key that normalizes to exactly `serveraddress` and filters every other address key.

`OutgoingCallTracingTests` in the integration suite sends one request to `POST /address/enrich`
against Postgres and a Raadtilbolig on a loopback socket, and reads the exported trace: the database
and provider spans are the request span's children, the provider's path is its template, and neither
the address nor the query's email ships. Its contract-test namesake sends an envelope through the SDK's
own transport and finds no span for it, and `EntraMailRouterTraceExportTests` finds the router's
Resend call under its callout's span, with neither the code nor the recipient in the export. The
integration test also continues the web's trace and finds no trace header on Raadtilbolig's token call,
whose client keeps Sentry's handler, or on its housing call, whose client drops it.

## Worth knowing

- **Every trace is sampled, in every environment**, unless a .NET host's configuration sets
  `Sentry:TracesSampleRate`, which wins. **`/health` is never traced** ([traces](#traces)).
