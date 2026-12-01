# AGENTS.md — apps/api/src/FinoboPlatform.Infrastructure

The adapters: its folder layout. Rules for `Persistence/` are in its own file.

## Layout

```
FinoboPlatform.Infrastructure/  the adapters
  Persistence/                  the generated context and Entities/, the hand-written partials,
                                Connection/, Scopes/, Rpc/, and one folder per repository area
  Raadtilbolig/                 the address provider
    Seed/                       the seeded provider: homes.json and the handler that answers from it
  HubSpot/                      the HubSpot transport: portal guard, retry, the two stand-ins
    Banks/                      the bank property's visible options, onboarding's bank list
  Calculators/                  the configured market the refinancing Director assumes
  Sms/                          the logging SMS client
  Otp/                          the per-number quota counters
  Http/                         the outgoing clients' address and retry policy
  Jobs/                         the retry plan the scheduled jobs share, the run through it and its runtime bound
  Telemetry/                    Sentry/ (the shared SDK settings, the PII scrubbers, the trace exporter) and PostHog/
```
