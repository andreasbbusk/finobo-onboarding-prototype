---
name: error-handling
description: Error-handling and Sentry conventions for `apps/api` and `apps/web`. Use when adding an exception type or error code, writing a `catch`, logging, or touching the Sentry filter or scrubber.
---

# error-handling checklist

## When to use

- TRIGGER when: adding a new exception type or error code; writing a `catch`; a best-effort side effect (email, SMS, analytics, notifications); about to type `Console.WriteLine`, `console.log` or `console.error`; touching `Core/Errors/`, `Api/Errors/`, `Api/Telemetry/` or the Sentry scrubber; an error component in `apps/web`.
- SKIP: endpoint or service work that only throws existing exceptions; generated code; config edits.

- Client-facing failure: throw the typed `AppException` subclass for its code. A raw `throw` is for genuine bugs only (opaque 500).
- Wrap Npgsql/EF/`HttpClient` exceptions in `InternalErrorException` or `BadGatewayException` with the cause as `innerException`.
- Status hygiene: a real bug is never a 4xx (skips Sentry); an expected condition is never a 5xx (pages).
- No swallowing `catch`: rethrow, return a typed result, or `SentrySdk.CaptureException` plus an `ILogger` line.
- `SentrySdk.CaptureException` and `LogError` do not put a 4xx in Sentry (filter suppresses it, `LogError` is a breadcrumb); use `CaptureMessage` or Log Analytics.
- Best-effort side effect failed: catch, `CaptureException` and an `ILogger` warning, then continue.
- `FinoboPlatform.Core` only throws: no Sentry or logging reference.
- Log through `[LoggerMessage]` `ILogger` methods.
- No PII in `details` (reaches client and Sentry); cause goes in `innerException`.
- New PII-capable field: add its key to `apps/api/pii-redaction.json` in the right tier plus a case in `apps/api/pii-redaction.cases.json`, same change. Never enable Sentry `EnableLogs`.
- New error code: `ApiErrorCode`, `ApiErrorCodes.WireValue` and `packages/api-contracts/shared/errors.ts` in the same PR.
- Never write an error response by hand: `ErrorEnvelope.WriteAsync` only. Web branches on `error.code`, never message text.
- Run `dotnet build|test|format` from `apps/api`, never the repo root.

Reasoning, exception table, decision table: [`docs/conventions/error-handling.md`](../../../docs/conventions/error-handling.md).
