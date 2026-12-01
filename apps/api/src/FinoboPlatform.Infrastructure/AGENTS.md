# AGENTS.md — apps/api/src/FinoboPlatform.Infrastructure

The adapters: its folder layout. Rules for `Persistence/` are in its own file.

## Layout

```
FinoboPlatform.Infrastructure/  the adapters
  Persistence/                  the generated context and Entities/, the hand-written partials,
                                Connection/, Scopes/, Rpc/, and one folder per repository area
  Identity/                     the Entra native-authentication clients and the Graph client
  Raadtilbolig/                 the address provider
  HubSpot/                      the HubSpot transport: portal guard, retry, the two stand-ins
    Banks/                      the bank property's visible options, onboarding's bank list
  Calculators/                  the configured market the refinancing Director assumes
  Meetings/                     the meeting link's Graph calls (the consultant group, its free/busy, the booking), the invitation queue and the free-times refresh
  Sms/                          inMobile and the stand-ins
  Otp/                          the per-number quota counters
  ServiceBus/                   what every queue shares: the dead-letter purge, the redelivery backoff, the failure reason, the processor errors that need a person
  Http/                         the outgoing clients' address and retry policy
  Jobs/                         the retry plan the scheduled jobs share, the run through it and its runtime bound
  Telemetry/                    Sentry/ (the shared SDK settings, the PII scrubbers, the trace exporter) and PostHog/
```
