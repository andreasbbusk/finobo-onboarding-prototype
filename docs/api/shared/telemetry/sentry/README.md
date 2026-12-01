# Sentry

An unhandled server-side failure becomes an Issue, redacted first. An expected
client error never does, `SendDefaultPii` is off and not configurable, and the SDK's
structured-log channel is off. Error events ship through the Sentry SDK, and the request
traces and log lines of the API and the Entra mail router through OpenTelemetry to Sentry's OTLP endpoints, redacted on the way
([traces](traces.md), [logs](logs.md)). What personal data an event may keep and what never
ships is in [`pii-scrubber.md`](pii-scrubber.md#what-an-error-event-may-keep).

```mermaid
flowchart TD
    Throw["An exception reaches<br/>Sentry's middleware"] --> Split{"ExpectedClientErrorFilter:<br/>an expected client error?"}
    Split -->|"AppException under 500,<br/>framework 4xx"| Warn["No capture.<br/>Warning line on stdout:<br/>RequestId, StatusCode, ErrorCode,<br/>Method, Path"]
    Split -->|"ServiceUnavailableException"| Known["No capture.<br/>Its cause raised its own Issue"]
    Split -->|"BadGatewayException<br/>marked a provider outage"| Outage["No capture.<br/>Not ours to fix"]
    Split -->|"other 5xx and everything unclassified"| Scrub["SentryPiiScrubber:<br/>serialize with the SDK's writer,<br/>walk as JSON, read back"]
    Scrub --> Walk{"Did the walk succeed?"}
    Walk -->|"yes"| Issue["Issue in Sentry,<br/>redacted, tagged with RequestId"]
    Walk -->|"no"| Drop["Dropped. Nothing is sent"]
```

`ExpectedClientErrorFilter.Filter` returns `true` to *suppress*, which is easy to get
backwards, and a test pins both directions. Both branches are logged
either way: `PlatformExceptionHandler` writes a 4xx at `Warning` and a 5xx at `Error`, so
a 4xx trend is a query over `ErrorCode` in Log Analytics or Sentry's logs, never an Issue. What survives the filter goes to `SentryPiiScrubber`
as `BeforeSend`, which rebuilds the payload as redacted JSON and returns `null` if the
walk throws. On stdout, Issue and log lines correlate on
`HttpContext.TraceIdentifier`, carried as `RequestId`; in Sentry, a log line carries the trace id its Issue does.

This folder covers Sentry as the API ships to it. [`logs.md`](logs.md) is about exporting the
API's log lines to Sentry; the `ILogger` and stdout setup they come from is
[`../logging.md`](../logging.md).

| File                                | What it covers                                                                 |
| ----------------------------------- | ------------------------------------------------------------------------------ |
| [`setup.md`](setup.md)              | initialization, the DSN that must not throw, environments and releases         |
| [`pii-scrubber.md`](pii-scrubber.md) | the scrubber that redacts every event, what an error event may keep, what an event leaves out |
| [`traces.md`](traces.md)            | request traces through OpenTelemetry, outgoing calls, SQL text, sampling        |
| [`logs.md`](logs.md)                | the log export to Sentry through OpenTelemetry                                 |
| [`issues.md`](issues.md)            | the 4xx-versus-5xx seam and reporting an Issue on purpose                      |
| [`alerts.md`](alerts.md)            | the alert rules and cron monitors                                              |
| [`dashboards.md`](dashboards.md)    | the dashboards                                                                 |
