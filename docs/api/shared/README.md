# Cross-cutting

Everything a request passes through before a business module sees it. **One document
per feature, and it is the whole story for that feature** — the shape, the
measurements, the traps and the decisions, so there is no second page at a different
depth to keep in step. What belongs to the composition rather than to any one stage is
here; what belongs to none of them is in
[`docs/api/reference/cross-cutting.md`](../reference/cross-cutting.md).

## The features

| Feature                                     | Triggered by                                                              |
| ------------------------------------------- | ------------------------------------------------------------------------- |
| [Error envelope](errors.md)                 | any `AppException`, a framework 4xx, an unmatched route, the rate limiter  |
| [Rate limiting](rate-limiting.md)           | a route that opts into one of the named policies                       |
| [Auth guards](auth-guards.md)               | a route that declares a credential — a session or a service token, before its body is bound |
| [The onboarding proof chain](proof-chain.md) | the pre-account credential the otp, onboarding and meetings routes share |
| [Entra](entra.md)                           | a customer sign-in, a refresh, a token this API validates, a directory write |
| [Email](email.md)                           | an email or phone change (the codes Finobo mails to the current and then the new address, or texts to the new number, and the confirm steps that redeem them) or an Entra sign-up or reset code, which the Entra mail router mails |
| [Trusted-proxy client IP](client-ip.md)     | every request, before anything reads the connection IP                    |
| [Sentry](telemetry/sentry/README.md)                       | a 5xx or genuinely unhandled exception — never a 4xx, nor a 503 whose cause already raised an issue |
| [Logging](telemetry/logging.md)                     | every request but a healthy `/health`, opened on the way in and closed on the way out |
| [Analytics (PostHog)](telemetry/analytics.md)       | a module raising a domain event                                           |
| [HubSpot transport](hubspot.md)             | a feature calling HubSpot: the lead upload                                |
| [HubSpot upload](hubspot-upload.md)         | an onboarding lead, queued on Service Bus                                 |
| [Service tokens](service-tokens.md)         | the machine credential behind a purpose — verified per request, minted and revoked off the request path entirely |

## The request pipeline

```mermaid
flowchart TD
    Req(["Request"]) --> FH["Forwarded headers<br/>ingress networks only"]
    FH --> RLog["Request log opens"]
    RLog --> EH["Exception handler"]
    EH --> BL["Request-body limit<br/>rethrows a bare 413"]
    BL --> RL["Rate limiter<br/>per route, per client IP"]
    RL -- "over limit" --> Env["Error envelope<br/>one writer"]
    RL -- "allowed" --> AG["Auth guards<br/>only for a route that declared one"]
    AG -- "refused" --> EH
    AG -- "allowed" --> AL["Second rate limiter<br/>per route, per account or phone proof"]
    AL -- "over limit" --> Env
    AL -- "allowed" --> EP["Endpoint, or the 404 fallback"]
    EP -- "throws" --> EH
    EP -- "body over the limit" --> BL
    BL -- "rethrows" --> EH
    EH -- "maps to code and status" --> Env
    EH -. "5xx only, PII scrubbed" .-> Sen["Sentry Issue"]
    EP --> Out(["Response"])
    Env --> Out
    Out --> Line["Completion line<br/>JSON on stdout"]
```

The order is load-bearing at each of these points, and each one is a defect if reversed.

1. **Forwarded headers run first**, because the rate limiter reads the end-user IP from
   the connection.
2. **The request log wraps the exception handler**, so its completion line reports the
   status the client was actually sent rather than the 200 the response still carried
   when the exception passed through.
3. **The request-body limit's rethrow sits directly inside the exception handler**,
   because body binding answers an oversized body with a bare 413 instead of throwing, and
   the rethrow has to land in the handler to come back as an envelope; see
   [the request-body limit](#the-request-body-limit).
4. **The rate limiter sits inside the exception handler**, so a failure in the limiter
   itself still comes back as an envelope.
5. **The guards sit after the limiter and before the endpoint**, so **401 precedes
   400** and an unauthenticated caller never learns what the body has to contain. That
   is an information-disclosure property, not a cosmetic ordering, and it is why a
   guard is endpoint metadata read by middleware rather than an endpoint filter — a
   filter runs after model binding and after validation.
6. **The second limiter sits after the guards**, because the signed-in account or the
   phone proof it counts per is established only once a guard has verified it. It is the
   same limiter mounted a second time; see
   [`rate-limiting.md`](rate-limiting.md#per-account-and-per-proof-limits).

`PlatformPipeline` holds this sequence in one place that both `Program.cs` and the
test hosts call, because a mirrored sequence is one that can lose a stage silently;
see [`auth-guards.md`](auth-guards.md). A host that deliberately composes something
else — the probe hosts, and the unguarded half of `OnboardingApiHost` — still calls
the parts directly, because their subject *is* the difference.

Routing is already in front of all of it: `WebApplication` inserts `UseRouting` at the
head of the pipeline, which is what lets the guards read the endpoint's own metadata.

## What this sequence is actually pinned by, and what it is not

Sharing the sequence bounds the drift; it does not by itself prove any stage is
mounted. Measured by mutating the method body and the call site, one mutation at a
time:

| Mutation | Result |
| -------- | ------ |
| delete the `UsePlatformAuthorization` call | **the build fails** — `error IDE0005` on the now-unnecessary `using FinoboPlatform.Api.Auth;` at `PlatformPipeline.cs(1,1)`. Delete that too and 20 tests fail |
| move it above the rate limiter | 1 test fails — `PipelineCompositionTests.The_composition_root_runs_the_limiter_ahead_of_the_guards` |
| replace `app.UsePlatformPipeline()` with an inlined sequence omitting the authorization call | **the build fails** the same way — `error IDE0005` on `using FinoboPlatform.Api;` at `Program.cs(1,1)`. Delete that too and 2 fail (and before `PipelineCompositionTests` existed: **none**, at 1133/1133) |
| inline it with the authorization call but without `UsePlatformErrorHandling` | the same 2 fail |
| delete the `UsePlatformAccountRateLimiting` call | 4 tests fail in `RateLimitingTests`, among them `Counts_an_account_policy_per_account_behind_one_ip` |
| delete the `UsePlatformResponseContract` call | **passes** |
| delete the `UsePlatformTrustedProxy` and `UsePlatformRequestLogging` calls | **passes** |

So what is pinned is that the guards run, that the limiter runs ahead of them, that
the second limiter runs, and that a guard's refusal reaches the client as the envelope. **Nothing pins the other
three**, in either place — the suites that cover them compose their own pipelines, so
a green suite is evidence that a route's guards are mounted in production and is not
evidence that the request log or the response validator are.

That last one is architecture rule 6's runtime half, unpinned at both the method body
and the call site. Closing it needs an endpoint that deliberately answers off-contract,
which the real host cannot have, so it is a tracked follow-up rather than something
this document should imply is covered.

## The request-body limit

Kestrel reads at most 1 MB (1,048,576 bytes) of request body, for every route;
`PlatformRequestBodyLimitStartup` sets it. Kestrel's default is 30 MB, which lets a few
concurrent anonymous requests fill the memory of the single replica before any guard or
validation has an opinion on the body. Every body in `openapi.json` is JSON, and the largest
the contract's bounds allow, `POST /onboarding/calculate` with every loan and the 32,768
characters of `enrichmentData`, stays below roughly a quarter of the limit.

A body over the limit is answered 413 with `bad_request` and `Request body too large`,
whether `Content-Length` declares it or a chunked body crosses the limit while it is read. A
chunked body's framing counts towards the limit, so its payload is refused slightly earlier.
A route whose guard refuses the request never reads the body, so it answers 401 or 403
instead. `RequestBodyLimitTests` runs `Program.cs` on Kestrel, because `TestServer`
enforces no body limit.

## Startup order

`Program.cs` adds configuration first, because every later call binds its section as it
runs. Logging comes next: it clears the default providers, and Sentry adds a provider of
its own that has to survive that. Sentry then comes before everything else it might have
to report on. The rest of the builder order is alphabet soup — only these three matter, plus one
rule: an implementation registered with `TryAdd` goes before the module whose `TryAdd` default it
replaces, as `AddHubSpotUpload` goes before `AddOnboardingModule`.

## Where the code lives

```
src/FinoboPlatform.Api/Auth/              the guards, their metadata and middleware
src/FinoboPlatform.Api/Errors/            the envelope, the handler, the 404 fallback
src/FinoboPlatform.Api/Http/              client IP, headers, rate-limit policies, the request-body limit
src/FinoboPlatform.Api/Telemetry/         Sentry, logging and analytics wiring
src/FinoboPlatform.Core/Auth/             the request identity and the person lookup port
src/FinoboPlatform.Core/ServiceTokens/    the purposes, the hash, the verifier, the CLI's operations
src/FinoboPlatform.Core/Errors/           the exception hierarchy and the error codes
src/FinoboPlatform.Core/Telemetry/        the analytics interface
src/FinoboPlatform.Infrastructure/        the PII scrubber, the PostHog client
```

The layering rule that keeps `Core` free of ASP.NET Core is in
[`apps/api/src/AGENTS.md`](../../../apps/api/src/AGENTS.md#the-reference-rule), and the .NET toolchain
traps are in [`apps/api/AGENTS.md`](../../../apps/api/AGENTS.md). The two decisions behind this
layer are recorded with the features they belong to: N6 on the envelope in
[`errors.md`](errors.md), N7 on per-replica limits in
[`rate-limiting.md`](rate-limiting.md).
