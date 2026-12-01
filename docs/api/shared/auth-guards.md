# Auth guards

The credentials an endpoint can require. Each is an authorization policy, enforced by the
framework's `AuthorizationMiddleware` between routing and the endpoint's delegate. Policies,
rather than middleware of our own, buy three things: a token is validated locally against the
tenant's cached metadata, so an authenticated request reaches no provider; the framework
refuses to serve an endpoint whose policy nothing evaluated; and an endpoint that declares
two policies gets one combined policy, so declaration order decides nothing.

```mermaid
flowchart TD
    Req(("Request to a route<br/>that declared a policy")) --> Mw["AuthorizationMiddleware,<br/>before model binding"]
    Mw --> Sch{"Does the policy<br/>name a scheme?"}
    Sch -- "Customers" --> Jwt["JwtBearer: signature, issuer,<br/>audience, lifetime, scope"]
    Sch -- "ServiceToken" --> Svc["SHA-256 against<br/>platform.service_token"]
    Sch -- "none, the proof cookie" --> Proof["HMAC and expiry<br/>on the onboarding cookie"]
    Jwt -- "refused" --> U401["401 unauthorized<br/>Authentication required"]
    Svc -- "refused" --> U401
    Svc -- "accepted" --> Bind
    Jwt -- "accepted" --> Ctx["IAuthContext established<br/>from oid and preferred_username"]
    Ctx --> Floor["RevocationFloor:<br/>person.sessions_valid_from against the token's iat"]
    Floor -- "issued below the floor" --> U401
    Floor -- "not below it" --> Bind["Model binding, then schema validation"]
    Proof -- "absent, forged or expired" --> F403["403 forbidden<br/>Phone verification required"]
    Proof -- "live" --> Bind
    Bind --> EP["Endpoint"]
```

Everything above `Bind` happens before the request body is read. An unauthenticated caller
gets 401 and never learns which fields the body requires, and `AuthGuardOrderingTests` pins
that.

## The policies

| Convention | Policy | Scheme it names | Refuses with |
| ---------- | ------ | --------------- | ------------ |
| `.RequireAuth()` | `Authenticated` | `Customers` | 401 |
| `.RequirePhoneVerifiedProof()` | `PhoneVerifiedProof` | none | 403 `Phone verification required` |
| `.RequireServiceToken(purpose)` | `ServiceToken` | `ServiceToken` | 401 `Authentication required` |

The customer policy is built by the `Customer(...)` builder in `PlatformAuthenticationStartup`,
and the revocation floor rides on that builder, so no route can opt out of it (D153).

No route that takes a session asks for a phone. The proof cookie is the only phone
credential, and only the pre-account funnel takes it. `platform.person.phone_confirmed_at` is
stamped when the funnel completes and when a phone change is confirmed, and no guard reads it.

Seven auth routes declare nothing, because they are how a session is obtained: login, sign-up
and its confirm, the verify-email resend, both halves of the password reset, and refresh.
Where a flow is open, the opaque flow id the API handed back is the credential, and rate
limits bound guessing it; [`auth.md`](../modules/auth.md) has the routes.
`POST /onboarding/confirm-account` declares the proof alone: it is where a pre-account caller
becomes an account holder, so there is no session to ask for yet.

## Where the refusal shape comes from

`PlatformAuthorizationResultHandler` replaces the framework's result handler, which would
write a bare status and a `WWW-Authenticate` header. It **throws** instead, so a refusal goes
through the same 4xx-versus-5xx split as every other exception and leaves as the
[error envelope](errors.md).

Choosing between 401 and 403 needs one fact: a **challenged** result carries no
`AuthorizationFailure`, so the failed requirements are unknown exactly when the caller was
anonymous. The handler reads the policy's own requirements instead. Only the session policies
carry `DenyAnonymousAuthorizationRequirement`, so a policy that asks only for the proof cookie
answers the proof's 403. The proof is a signed cookie, not an identity, and a
pre-account caller has no session to challenge for.

A failed `RevocationFloorRequirement` is read before any other refused requirement, because a
combined policy can fail both and a dead session is the one the caller can act on. Its 401 is
byte-identical to the one an absent token gets.

## The schemes

| Scheme | Registered when | What it validates |
| ------ | --------------- | ----------------- |
| `Customers` | `Entra:Customers` is present | an External ID token, against the tenant's metadata |
| `Staff` | `Entra:Staff` is present | a workforce token; no environment configures one (D125, D133) |
| `ServiceToken` | always | a shared secret against `platform.service_token`; see [`service-tokens.md`](service-tokens.md) |

**No default authenticate scheme is configured**, so a route stays anonymous unless its policy
names one, and a token presented to an open route is inert. With exactly one scheme
registered the framework treats it as the default anyway, so on a host with no tenant
configured `UseAuthentication` runs the service-token scheme on every request. That is why
its handler answers `NoResult` unless the endpoint declared a purpose.

`UseAuthentication()` and `UseAuthorization()` are called explicitly, in `PlatformPipeline`'s
order. Left to `WebApplication`, both are mounted ahead of all user middleware, outside the
error envelope and the rate limiter, and an exception from a scheme then reaches the client
as a raw throw.

## The identity a token establishes

The customer scheme's `OnTokenValidated` is chained onto the handler `Microsoft.Identity.Web`
installs, which is what refuses a token carrying neither a scope nor a role. Ours fills
`AuthContext` from the validated principal: `oid` becomes `AuthenticatedUser.Id`,
`preferred_username` its `Email`, and the presented token is kept for the calls that act for
the caller. `oid` is what `platform.person.auth_user_id` holds and what `auth.uid()` returns
inside every customer policy; the rest of the token is in [`entra.md`](entra.md).

`IAuthContext` is a scoped null object that is always present. Outside an authenticated route
it **throws 401 from `Caller`**, because a nullable identity reads as authenticated to an
endpoint that forgets to check it. `IPhoneVerifiedProofContext` has the same shape for the
pre-account credential and throws 403.

## The revocation floor

Revoking an account at the provider kills its refresh tokens and leaves the access tokens it
already issued valid until they expire (D152). So the customer policy compares the token's
`iat` against `platform.person.sessions_valid_from` and refuses a token issued before it. A
null floor refuses nothing.

| Written by | Why there |
| ---------- | --------- |
| `POST /auth/signout/all` | after the provider revoke, so no refresh can mint a token between the two that the floor would accept |
| a password change or reset | before the re-sign-in, so the new session survives and every older one does not |

The web's own sign-out writes nothing, since it calls no endpoint (D178). `sessions_valid_from`
is outside the `authenticated` column UPDATE grant: a caller who could write it could move it
backwards and undo their own sign-out.

`Core/Auth/RevocationFloor.cs` owns the arithmetic. `Refuses` is
`iat + IssuanceBackdate < floor`, and `IssuanceBackdate` is 301 seconds, the gap this
tenant's tokens carry between their `iat` and the wall clock
([`entra.md`](entra.md#the-301-second-issuance-backdate)). Without it, a token minted this
second reads as five minutes old, and a floor raised in the last five minutes refuses the
session it was raised to spare.

`From` truncates the floor to a whole second, like `iat`. So a token issued in the same second
as the revocation is accepted, and in wall-clock terms that hole is one to two seconds wide.
It is the deliberate choice over an untruncated floor, which would refuse the fresh session a
password change hands back. The token that slips through is the signing-out caller's own, and
the refresh token behind it is already dead, so the window cannot be extended. It is still not
a defence against a token someone else holds that was minted in those seconds.

`RevocationFloorRequirementHandler` reads `iat` as the bare claim and treats an absent or
unreadable one as `DateTimeOffset.MinValue`, so every floor refuses a token that cannot be
dated. It leaves an anonymous caller unsatisfied rather than refusing, so
`DenyAnonymousAuthorizationRequirement` answers and the caller gets 401.

## Worth knowing

- **No authorization handler takes a constructor dependency.** The framework constructs every
  registered handler on any authorized request, whatever the policy asked for, so a
  dependency a host lacks would break every guarded route on it. Each handler resolves its
  port from the request when its own requirement runs.
- **The policy set of every endpoint is pinned as a list.**
  `AuthGuardContractTests.Every_guard_a_real_endpoint_declares_is_the_one_it_should` compares
  an `operationId -> policies` map, with unguarded endpoints written as `none`, so a policy that
  arrives fails as loudly as one that goes. The contract diff cannot stand in for it:
  `openapi.json` publishes no credential, so adding, removing or reordering a policy leaves it
  byte-identical.
- **An endpoint whose policy nothing evaluated is a 500, not a served request.** That the
  middleware is mounted in the real host is a separate test, `PipelineCompositionTests`, run
  against the `Program.cs` host.
- **No tenant configured means no customer scheme**, and a policy naming it fails at request
  time rather than at boot. `dotnet build` boots the host to emit `openapi.json`, so a scheme
  registered eagerly would fail every build on a machine without a tenant.
- **The service-token bearer check is stricter than RFC 6750, with no recorded reason.** It
  wants exactly `Bearer ` (case-sensitive, trailing space) and refuses a repeated header. The
  customer scheme uses `JwtBearer`'s case-insensitive reader, so the two differ.
- **`AuthContext.Establish` is public**, because the scheme that calls it is in another
  assembly. `WritableContextUsageTests` fails when any file in `src/` outside `Api/Auth/` and
  `Core/Auth/` names a context with a public `Establish`, so only the auth code names it.
