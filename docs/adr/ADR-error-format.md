# ADR: Keep the error envelope for now, move to RFC 9457 `ProblemDetails` later

## Status

Accepted — 2026-08-21, René. Decision **N6**.

## Context

Every error the API returns carries one envelope:

```json
{ "error": { "code": "validation_error", "message": "…", "details": { } } }
```

The codes are defined twice, in `FinoboPlatform.Core` and in
`packages/api-contracts/shared/errors.ts`, and `apps/web` branches on `ApiError.code`,
never on message text (`apps/web/src/lib/api/action-result.ts`). The code is the contract;
the message is for people. Where one code has to mean two things, `details` carries the
difference as a schema the client parses. The password change's two 401s are both
`unauthorized`, and `{ "passwordChanged": true }`, read through
`updatePasswordFailureDetailsSchema`, is what tells them apart. Nothing may read the message
instead. [`errors.md`](../api/shared/errors.md) has the paths and which of them carry
`details`.

**Amended 2026-10-14 (PLAT-606).** The decision started with nine codes. Booking a meeting
added two more, because `details` could not carry the difference for either. `in_progress`
(409) tells the client to wait and retry, where `conflict` tells it to pick another time.
`not_confirmed` (504) says an upstream write may exist, where `bad_gateway` says nothing was
written. A 5xx carries no `details` at all, so that one could only be a code. The envelope and
the rest of this decision are unchanged.

ASP.NET Core's own default is RFC 9457 `ProblemDetails`, and it is the better long-term
answer:

- It is an IETF standard rather than a shape we maintain.
- ASP.NET Core supports it first-class through `IProblemDetailsService`, and OpenAPI
  describes it natively, so it costs less to keep correct.
- Any third party we expose an API to will expect it.

## Decision

**Keep the envelope. Move to `ProblemDetails` as its own versioned change.**

The envelope was kept through the port from TypeScript because behavioural parity was what
made the port checkable: a wire-format change in the same step would have looked the same as
a parity failure. The port is done, so that reason is spent. What holds the envelope now is
only that nobody has scheduled the move.

## Alternatives considered

**Keep the envelope permanently.** Rejected. It is a shape we maintain for no benefit, and it
is the wrong thing to hand a partner integration.

**Move during the port.** Rejected for the parity reason above.

## Consequences

- The error responses are not in `apps/api/openapi.json`, which documents success responses
  only. So the client's error handling is hand-written (`shared/errors.ts` and
  `client/api-fetch.ts` in `packages/api-contracts`), and `CrossLanguageContractTests` is
  what keeps the C# and TypeScript code sets equal. `ProblemDetails` would put the error
  responses in the document and make them generated like the rest.
- Generated response schemas are strict (N10), so a format change fails the build at the
  next regeneration instead of drifting.
- `ErrorEnvelope` is the envelope's only writer. `ProblemDetails` appears only inside
  `RequestValidationProblemTranslator`, which turns the framework's validation failure into
  the envelope.

### The plan, when it happens

1. **Map the codes onto stable `type` URIs**, one per code, under a Finobo namespace.
   `ProblemDetails` carries `type`, `title`, `status`, `detail` and extension members, so
   nothing in the envelope is lost. Keep a `code` extension member if the URI mapping proves
   awkward at the call sites: the requirement is that `apps/web` keeps branching on a stable
   token, not how the token is spelled.
2. **Keep `details` absent where it is absent today.** It is left out on purpose on those
   paths, and a migration that starts filling it in leaks validation internals.
3. **Regenerate the contracts and fix the client in one PR.** Once the error responses are in
   `openapi.json`, that is a mechanical change rather than a survey.
4. **Version it.** It is a breaking change for any consumer outside this monorepo, so it
   ships as one, even while the only consumers are ours.

## Revisit when

No revisit trigger is set. The one this ADR had, a parity run against the TypeScript
backend, was dropped along with that backend, and nothing has replaced it.
