# AGENTS.md — apps/api/src/FinoboPlatform.EntraMailRouter

The Entra mail router, a second small host: its folder layout and what it may reference.

## Layout

```
FinoboPlatform.EntraMailRouter/ the router Entra's custom email provider calls: /health, /otp-send
  Authentication/               the bearer scheme and the policy that admits only Entra's service
  OtpSend/                      the callout's endpoint, handler, mail, send cap and Requests/
  Telemetry/                    JSON console logging and Sentry
```

## The reference rule

`EntraMailRouter` is its own deployable with its own image, so it never ships the API inside it. It
references `Email` to send the code, and `Infrastructure` for the Sentry settings, the PII scrubber
and the issue reporter it shares with the API. `ContractTests` references it to stand it up in
memory, as it does the API.
