# Error envelope

Every error response this API sends is the same JSON object:
`{ "error": { "code", "message", "details"? } }`. Three paths produce it, and all three write
it through one method, because a second spelling of a contract is a break that nothing fails
on.

```mermaid
flowchart LR
    Throw["A throw:<br/>AppException, framework 4xx,<br/>or anything else"] --> Handler["PlatformExceptionHandler<br/>classify + log"]
    Unmatched["A request no endpoint matched"] --> Fallback["MapPlatformNotFound<br/>404 not_found"]
    Over["A request over its policy allowance"] --> Limiter["RateLimits rejection<br/>429 + Retry-After"]
    Body["A body that fails its DataAnnotations"] --> Translator["RequestValidationProblemTranslator<br/>throws BadRequestException"]
    Translator --> Handler
    Handler --> Writer["ErrorEnvelope.WriteAsync<br/>its own JsonSerializerOptions"]
    Fallback --> Writer
    Limiter --> Writer
    Writer --> Client["Client:<br/>status + error.code,<br/>error.message, error.details?"]
```

`PlatformExceptionHandler` is the only path that classifies. An `AppException` keeps its
status, code, message and details. A `BadHttpRequestException` in the 4xx range becomes
`bad_request` with the framework's own message, so a malformed body stays the client's
mistake. Anything else becomes an opaque 500, whose cause reaches the log and Sentry and never
the client. The other two paths already know their answer and call the writer directly.

One framework 4xx does not get the framework's message: a body that failed inside
`System.Text.Json` would put `Failed to read parameter … from the request body as JSON`, a C#
parameter name and type, on the wire. It is matched before the general 4xx branch and
answered `Request validation failed`, with `details` keyed by the JSON path the serializer
stopped at: `{"$.loans[0].interestRate":["Invalid"]}`, or `["Required"]` under the path of each
of the first few missing properties the serializer lists. The path stops before the first segment
that is not a whole ASCII name or an array index, because a key the caller chose, such as an
unknown key on a strict body, an `enrichmentData` key or any key just before malformed JSON, is
the caller's own text. An identifier-shaped key, including one the caller chose, is echoed to that
caller only and never logged. The serializer's message never goes out.

.NET's validation filter answers in RFC 9457 `ProblemDetails` unless an
`IProblemDetailsService` claims the response. `RequestValidationProblemTranslator` claims
exactly that case, declines every other, and **throws** rather than writing, so a bad payload
is classified, logged and kept out of Sentry by the same code as every other 4xx.

## The codes

| Code | Status | Raised by |
| ---- | ------ | --------- |
| `bad_request` | 400 | `BadRequestException`; `FromRequestValidation` for a body that fails its DataAnnotations; a framework 4xx, which keeps its own status, such as the 413 for a body over the limit |
| `unauthorized` | 401 | `UnauthorizedException` |
| `forbidden` | 403 | `ForbiddenException` |
| `not_found` | 404 | `NotFoundException`, and the unmatched-route fallback |
| `conflict` | 409 | `ConflictException` |
| `too_many_requests` | 429 | the rate limiter, and `TooManyRequestsException` for a quota a handler enforces (the OTP module's 5-minute counters) or meets upstream (Entra) |
| `internal_error` | 500 | `InternalErrorException`, and every unclassified throw |
| `bad_gateway` | 502 | `BadGatewayException` |
| `validation_error` | 400 | `SchemaValidationException`, which no production code raises |
| `in_progress` | 409 | `InProgressException`: an earlier request on the same subject is still running, such as a booking for the same email, so the caller waits and retries rather than changing the request. Booking a meeting raises it |
| `not_confirmed` | 504 | `NotConfirmedException`: an upstream was sent a write and never confirmed it, so the write may or may not exist. Booking a meeting raises it, and as a 5xx it reaches Sentry |
| `service_unavailable` | 503 | `ServiceUnavailableException`: what the request needs is not there yet, and the caller may try again later. `GET /onboarding/banks` raises it when no bank list is stored and none could be fetched. It raises no Sentry Issue, because the failed refresh behind it already did |
| `daily_limit_reached` | 429 | `DailyLimitReachedException`: a cap counted over 24 hours is spent, so waiting a moment does not help. The OTP routes raise it when a number has used its codes or its wrong guesses for the day. A 4xx, so it raises no Sentry Issue |

`ApiErrorCode` in `Core` carries them, and `ApiErrorCodes.WireValue` their spelling: the
enum is the type-safe half and the strings are the contract. `CrossLanguageContractTests`
compares the set with `packages/api-contracts/shared/errors.ts` in **both** directions,
so adding or removing a code is one change across both halves. `apps/web` branches on
`ApiError.code` and never on message text (`apps/web/src/lib/api/action-result.ts`), so drift
here would break its error handling silently.

**The two 400 codes are the opposite way round from their names.** A request-schema failure is
`bad_request`. `validation_error` is still in the contract, and nothing in production emits it.

`AppException` is **abstract**, because an unclassified status and code would be a code the
contract does not carry. There is one type per outcome rather than one class behind
factories, so a call site is caught by what went wrong rather than by a status. It lives in
`Core` because an error the domain raises is a domain concept; `PlatformExceptionHandler`
lives in `Api` because HTTP is not.

## `ProblemDetails` is the planned successor to this shape

The envelope is decision N6. [`ADR-error-format.md`](../../adr/ADR-error-format.md) records
why RFC 9457 `ProblemDetails` is the better long-term answer and how to adopt it. What holds
the custom shape in place meanwhile is that it has two committed halves, the codes here and in
`packages/api-contracts`, with `apps/web` branching on them. Moving the wire format is a
coordinated change across all three, not a serializer setting. `openapi.json` documents
success responses only, so the envelope is not generated
([contract enforcement](../reference/contract-enforcement.md)).

The writer carries its own serializer options, so the envelope's bytes do not move when the
application's `JsonOptions` do. `UnsafeRelaxedJsonEscaping` is what makes a Danish message
reach the client and the logs as characters rather than `\u00e5` escapes; "unsafe" refers to
interpolating JSON into HTML, which an `application/json` body is not.

## `details` is absent, not null

Populating it everywhere would leak validation internals, so the rule is per path, not per
code. In production an `AppException` carries one in two places: a refreshed OTP challenge
token on a wrong code, and `passwordChanged` on the 401s of the password change and reset
([the two 401s](../modules/auth-password-change.md#the-two-401s)).

| Path | `details` |
| ---- | --------- |
| an `AppException` that was given one | **present** |
| a request-schema failure | **present**, the issue list |
| every other `AppException` | absent |
| a body System.Text.Json refused | **present**, keyed by JSON path |
| any other framework 4xx | absent |
| the opaque 500 | absent |
| the unmatched-route fallback | absent |

"The response has no `details`" is satisfied as easily by a handler that never set it as by
one that dropped it, so the tests pair each side against the other. `InternalErrorException`
and `BadGatewayException` put their cause in `cause`, which the handler never serializes. The
4xx warning line omits `details` too; see [`logging.md`](telemetry/logging.md#what-carries-4xx-visibility).

## What the ASP.NET Core pipeline does not do for you

- **A body it cannot bind short-circuits to an empty 400**, with no envelope and no
  exception, and only outside Development, so it looks correct locally.
  `RouteHandlerOptions.ThrowOnBadRequest` makes the failure travel as a
  `BadHttpRequestException` to the one handler.
- **A body over the request-body limit short-circuits to an empty 413**, whatever
  `ThrowOnBadRequest` says: body binding catches Kestrel's refusal and only sets the status.
  `UsePlatformRequestBodyLimit` rethrows it as a `BadHttpRequestException`, so the caller gets
  `bad_request` with `Request body too large` and the refusal gets its warning line. See
  [the request-body limit](README.md#the-request-body-limit).
- **`ExceptionHandlerMiddleware` logs every exception it hands to a handler at `Error`, 4xx
  included.** A wrong password would then look like our own failure, so
  `SuppressDiagnosticsCallback` drops the middleware's line; `PlatformExceptionHandler` logs
  the same exception with the request id, status and code. A `LogLevel.None` filter on the
  category would also silence the framework's two remaining lines, a response that had
  already started and a handler that threw, and no level filter can keep those while dropping
  the first.
- **`AddExceptionHandler<T>` falls back to an `IProblemDetailsService`** for anything its
  handlers decline, which would put RFC 9457 on the wire for the cases nobody classified. The
  delegate form of `UseExceptionHandler` is used instead, and the one problem-details service
  registered claims only a request-validation problem.
- **The default JSON encoder escapes `<`, `>`, `&`, `'` and every non-ASCII rune**, which is
  why the writer has its own options.
- **`AllowStatusCode404Response` is not set, and does not need to be.** The middleware
  rethrows a handler's 404 only while the response has not started, and the handler always
  writes the envelope before it returns.

## Worth knowing

- **`MapPlatformNotFound` is mapped last, and also answers a known path reached with the wrong
  method**, with the 404 envelope rather than a bare 405. It is `ExcludeFromDescription()`,
  which keeps it out of `openapi.json` and out of the guard that every described endpoint
  carries an `operationId` and a tag.
- **The rate limiter writes the envelope directly** rather than throwing
  `TooManyRequestsException`, to keep `Retry-After` ([rate limiting](rate-limiting.md#worth-knowing)).
- **`ResponseContractException` is deliberately not an `AppException`**, so a response that
  breaks its published schema is an opaque 500 with the detail in the log and Sentry.
- **Client-facing wording lives in one `…Messages` class per module**, and `apps/web` branches
  on the code, so rewording is a product decision rather than a breaking change. The module
  suites assert the strings literally. Neither the module messages nor the exception types'
  default messages have a recorded justification; they are inherited.
