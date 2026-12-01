# Auth guard

The one credential an endpoint can require: the phone-verified proof. It is an authorization policy,
enforced by the framework's `AuthorizationMiddleware` between routing and the endpoint's delegate.
A policy, rather than middleware of our own, buys two things: the framework refuses to serve an
endpoint whose policy nothing evaluated, and the check runs before the body is bound.

There are no sessions and no accounts, so no other credential exists. An endpoint with no policy is
public.

```mermaid
flowchart TD
    Req(("Request to a route<br/>that declared the policy")) --> Mw["AuthorizationMiddleware,<br/>before model binding"]
    Mw --> Cookie{"finobo_phone_verified<br/>cookie present?"}
    Cookie -- "no" --> F403["403 forbidden<br/>Phone verification required"]
    Cookie -- "yes" --> Proof["HMAC and expiry<br/>on the cookie"]
    Proof -- "forged or expired" --> F403
    Proof -- "live" --> Ctx["IPhoneVerifiedProofContext established"]
    Ctx --> Bind["Model binding, then schema validation"]
    Bind --> EP["Endpoint"]
```

Everything above `Bind` happens before the request body is read. A caller without the proof gets
403 and never learns which fields the body requires, and `AuthGuardOrderingTests` pins that.

## The policy

| Convention | Policy | Refuses with |
| ---------- | ------ | ------------ |
| `.RequirePhoneVerifiedProof()` | `PhoneVerifiedProof` | 403 `Phone verification required` |

Three routes declare it: `POST /onboarding/calculate`, `POST /onboarding/economic-check` and
`POST /meetings/book`. The proof is minted by `POST /otp/verify` and expires after an hour
([proof chain](proof-chain.md)).

The policy names no authentication scheme: `AddAuthentication()` registers none, and the requirement
handler reads the cookie itself. The proof is a signed cookie, not an identity, so a missing cookie
is a refusal (403), never a challenge (401).

## Where the refusal shape comes from

`PlatformAuthorizationResultHandler` replaces the framework's result handler, which would write a
bare status and a `WWW-Authenticate` header. It **throws** instead, so a refusal goes through the
same 4xx-versus-5xx split as every other exception and leaves as the [error envelope](errors.md).

`UseAuthentication()` and `UseAuthorization()` are called explicitly, in `PlatformPipeline`'s order.
Left to `WebApplication`, both are mounted ahead of all user middleware, outside the error envelope
and the rate limiter, and an exception from a handler would then reach the client as a raw throw.

## The context

`IPhoneVerifiedProofContext` is a scoped null object that is always present. Outside a guarded route
it **throws 403 from `Proof`**, because a nullable value reads as verified to an endpoint that forgets
to check it. The requirement handler fills it from the validated cookie; only the auth code names
the writable `Establish`, and `WritableContextUsageTests` fails when any other file does.

## Worth knowing

- **No authorization handler takes a constructor dependency.** The framework constructs every
  registered handler on any authorized request, whatever the policy asked for, so a dependency a
  host lacks would break every guarded route on it. The handler resolves its collaborators from the
  request when its own requirement runs.
- **The policy set of every endpoint is pinned as a list.**
  `AuthGuardContractTests.Every_guard_a_real_endpoint_declares_is_the_one_it_should` compares an
  `operationId -> policies` map, with unguarded endpoints written as `none`, so a policy that arrives
  fails as loudly as one that goes. The contract diff cannot stand in for it: `openapi.json`
  publishes no credential.
- **An endpoint whose policy nothing evaluated is a 500, not a served request.** That the middleware
  is mounted in the real host is a separate test, `PipelineCompositionTests`, run against the
  `Program.cs` host.
- **No proof secret means no codec**, and a guarded route then refuses every request. `dotnet build`
  boots the host to emit `openapi.json`, so a codec built eagerly would fail every build on a machine
  without the secret.
