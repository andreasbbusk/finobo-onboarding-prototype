# Telemetry

What the API emits, and where each kind goes. Structured logs go to stdout, which Container
Apps ingests into Log Analytics. Sentry gets Issues, traces, a scrubbed copy of the log lines
and cron check-ins. PostHog gets the product events. The folder mirrors the code in
`apps/api/src/FinoboPlatform.Api/Telemetry/` (`Logging`, `Sentry`) and `PlatformAnalyticsStartup`.

| File                                      | What it covers                                                                  |
| ----------------------------------------- | ------------------------------------------------------------------------------- |
| [`logging.md`](logging.md)                | the `ILogger` setup: structured JSON on stdout, the request log, levels         |
| [`analytics.md`](analytics.md)            | server-side product events to PostHog                                           |
| [`sentry/README.md`](sentry/README.md)    | Sentry: Issues, traces, logs, crons, the PII scrubber, alerts and dashboards    |

Not to be confused: [`logging.md`](logging.md) is how a log line is written and what it carries on
stdout; [`sentry/logs.md`](sentry/logs.md) is only the export that copies those lines to Sentry.
