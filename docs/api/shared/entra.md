# Entra

The customer half of the product authenticates against an Entra External ID tenant, reached
two ways. Sign-in, refresh, registration and the password reset go to its
native-authentication API, with this API acting as the customer's public client. Revoking
sessions, setting a password or an address, deleting an account and writing a new account's
name go to Microsoft Graph as the platform, on a certificate. No other identity provider is
configured, and the customer scheme accepts this tenant's tokens only.

```mermaid
sequenceDiagram
    autonumber
    participant W as apps/web
    participant A as apps/api
    participant T as Entra External ID
    W->>A: POST /auth/login
    A->>T: oauth2/v2.0/initiate (username)
    T-->>A: continuation token
    A->>T: oauth2/v2.0/challenge
    T-->>A: continuation token, challenge type password
    A->>T: oauth2/v2.0/token (grant type password)
    T-->>A: access token, refresh token
    A-->>W: 200 user and session
    W->>A: GET /auth/me (Authorization Bearer)
    A->>T: metadata and signing keys, once and cached
    A->>A: validate signature, issuer, audience, lifetime, scope
    A-->>W: 200 user, address from the person row
```

The browser never reaches the tenant. Native authentication publishes no CORS headers, so a
single-page app cannot call it at all; the API is the hop, and no token or continuation token
is ever handled by JavaScript. Step 10 is cached, so validating a token reaches no
provider. `apps/web`'s sign-out deletes its cookies and calls nothing (D178);
`POST /auth/signout/all` is the Graph revoke.

## The five clients, and why two are hand-written

| Concern | Library | Where |
| ------- | ------- | ----- |
| Token validation | `Microsoft.Identity.Web` | `Api/Auth/PlatformAuthenticationStartup.cs` |
| Directory writes | `Microsoft.Graph` | `Infrastructure/Identity/EntraDirectoryClient.cs` |
| Outgoing mail | `Resend` | `Email/ResendEmailClient.cs`, see [`email.md`](email.md) |
| The Graph credential | `Azure.Identity` | `Infrastructure/Identity/EntraGraphCredential.cs` |
| Native authentication | hand-written `HttpClient` | `EntraNativeAuthenticationClient`, `EntraNativeRegistrationClient` and `EntraNativePasswordResetClient`, over one `NativeAuthenticationTransport` |

Native authentication has no .NET library: Microsoft ships SDKs for Android, iOS, macOS, React
and Angular, and Learn says to call the API directly from anything else. So the last row is the
exception D151 allows, confined to `initiate`, `challenge` and `token`, the `signup/*` calls
and the `resetpassword/*` calls. `NativeAuthenticationTransport` owns the POST, the JSON read
and the two statusless failure shapes, so the three clients cannot disagree about what an
outage looks like. A refused step keeps its body: a registration hands back a fresh
continuation token on every answer, refusals included, and `Registration` stores it before
deciding what the failure means. `PasswordReset` does the same on the code step.

## What the tenant does that the code has to correct

| The tenant | What the code does |
| ---------- | ------------------ |
| answers `signup/continue` with `credential_required` on the email-with-password flow, so a code alone never finishes a registration | `HiddenPassword` draws a password to the tenant's own rule, which the customer never sees (D145); the client branches on the code, so a tenant that does not ask goes straight to the grant |
| answers `signup/start` with `user_already_exists` for a registered address, the question the call asks | `POST /auth/signup` answers 409 and says so |
| answers `initiate` and `resetpassword/start` with `user_not_found` before any password is sent | the sign-in client rewrites every client-side refusal to `invalid_credentials`; `PasswordReset` swallows every client-side refusal; an outage or a rate limit keeps its status on both |
| reports a reset's completion through a poll | only `succeeded` is success; `not_started` and `in_progress` are waited on for 15 s; `failed` is a refusal of the password; a poll still running when the window closes is no answer, and escalates |
| issues tokens whose `iss` is `https://{tenant-id}.ciamlogin.com/{tenant-id}/v2.0`, not the domain-prefix form Learn documents | nothing writes an issuer down; `Microsoft.Identity.Web` reads it from the tenant's metadata |
| returns a new refresh token on refresh, and revokes per account, never per device | `apps/web`'s sign-out calls nothing (D178); `POST /auth/signout/all` revokes every device, and the [revocation floor](auth-guards.md#the-revocation-floor) covers the access tokens a revoke leaves valid (D152, D153) |
| leaves every refresh token usable when Graph sets a password | `PATCH /auth/password` revokes, then writes, then raises the floor and signs the caller back in (D138) |

**The password change revokes first, because the other order locks the caller out.** A write
followed by a revoke makes the tenant refuse the new password with `AADSTS50126` for up to
about five minutes. A revoke followed by a write signs in within seconds, and a revoke alone
leaves the password grant working, which is why `POST /auth/signout/all` locks nobody out.
`AADSTS50126` is the wrong-credentials code, so from the caller's side the window does not
look like a revocation at all. The failure policy is in
[`auth-password-change.md`](../modules/auth-password-change.md).

## The token, and what is not on it

A customer access token carries `oid` (the account's object id), `sub` (pairwise per audience,
never used as identity), `preferred_username`, `name`, `scp`, `tid` and `ver`, and **no `email`
claim**. `aud` is the bare client id of `finobo-api-customers`, not its App ID URI, because the
registration's `requestedAccessTokenVersion` is 2.

`oid` is the identity: `platform.person.auth_user_id` holds it, `PlatformScopeFactory.ForUserAsync`
puts it into `request.jwt.claims`, and `auth.uid()` returns it inside every customer policy.
`preferred_username` fills `Caller.User.Email`, the address the customer signed in with, but
`GET /auth/me` answers with the person row's address, which contact mirroring keeps current
(D149).

`Microsoft.Identity.Web` maps claims onto long type names: `oid` becomes
`http://schemas.microsoft.com/identity/claims/objectidentifier`, so a lookup for a bare `oid`
on a validated principal finds nothing. Use `ClaimsPrincipal.GetObjectId()`.

## The 301-second issuance backdate

This tenant's tokens carry an `iat` and an `exp` about 301 s behind the wall clock. On the dev
tenant, `exp - iat` read 4592 s where the same response's `expires_in` read 4291 s, twice, on
unrelated tokens. The cause was never established: it could be the tenant, the clock, or the
native-authentication token endpoint. `The_tenant_backdates_an_issued_token_by_the_offset_the_floor_corrects_for`
measures it again whenever the live suite runs.

A raw `iat` compared against a wall-clock event therefore reads a token minted this second as
five minutes old. `RevocationFloor.IssuanceBackdate` is that number as a constant.

## The Graph credential

A managed identity lives in the workforce tenant and cannot hold application permissions in
the external one, so the API authenticates to Graph with a certificate (D148). Key Vault holds
it as `Entra--Customers--GraphCertificate` and publishes its PFX as a secret of the same name,
so it arrives through the vault configuration provider as `Entra:Customers:GraphCertificate`,
base64 PKCS#12. It is read as a secret because the certificate SDK returns the certificate
without its private key.

`EntraGraphCredential` loads it with `X509KeyStorageFlags.EphemeralKeySet`, so the private
key stays in memory. macOS does not support that flag (`PlatformNotSupportedException`), so a
developer's Mac loads it with the default key set. It is parsed once, inside the singleton factory that builds the Graph
client. In Development the host refuses to start without it, and the refusal names the
`az keyvault secret show` command that fetches it. A host that has no vault and is not
Development starts, then fails on its first directory call. A vault-backed revision cannot
get that far either way, because the startup check requires the certificate there too.
Creating, uploading and rotating it is in
[the tenant setup](../../setup/entra-tenant-setup.md#6-the-apis-graph-certificate).

## Failure classification

`IdentityFailureClassifier` runs on **every** call before its caller applies a 4xx, so a tenant
outage cannot disappear into the 401 a wrong password returns.

| What the provider did | Kind | What the caller sees |
| --------------------- | ---- | -------------------- |
| no answer, or a status of `0` | outage | 502 `bad_gateway`, and a Sentry Issue |
| a 2xx carrying no session or continuation token | outage | 502 `bad_gateway`, and a Sentry Issue |
| 5xx | outage | 502 `bad_gateway`, and a Sentry Issue |
| 429 | rate limit | 429 `too_many_requests` |
| any other 4xx | client error | the route's own refusal |

A 2xx whose body will not parse produced no answer either, so it is reported statuslessly and
escalates. Read as a client error instead, a tenant serving truncated or HTML bodies would
sign every customer out as "wrong password" and page nobody. The 502's message names the
operation in its wire spelling (`IdentityOperations.WireValue`), and that string reaches the
client, so renaming one changes a response body. The log line carries the operation, the
status and the provider's code and nothing else: the classifier logs because it is the one
place no address is in scope.

## Names reach the directory over Graph

The tenant drops registration attributes its user flow does not collect, with no error, so the
API does not depend on that configuration (D173): `Registration.NameAsync` writes `givenName`,
`surname` and `displayName` from the person row with one app-only `PATCH /users/{id}`. It runs
after the last step that can roll the account back. For `POST /auth/signup/confirm` that is the
attach; `POST /onboarding/confirm-account` still has the completion stamp after it, and a failed
stamp deletes the account, so `OnboardingService.ConfirmAccountAsync` names the account only
once the stamp has succeeded.

A failed name write is logged and captured to Sentry (`AuthModuleMessages.NamingFailed`, with
the account id and never the name), and the confirm answers as usual. The write does not take
the request's token, so a disconnect cannot cancel it, and it runs on a 15-second budget of its
own (`Timeouts.EntraAccountNaming`), a little over the 404 retry below.

## The 404 a just-created account answers

A just-created directory object answers **404** to its own delete and name write for several
seconds while the directory converges, and stays readable for several seconds after a delete.
`EntraDirectoryClient` retries a 404 for twelve seconds rather than trusting it, through one
`ConvergedAsync` helper, because a compensation that read the first 404 as "already gone"
would leave the account behind. A lookup by address polls the same way, for up to twelve
seconds, before it trusts an empty answer.

## Configuration

`Entra:Customers` carries five non-secrets and one secret. `bicep/api.bicep` sets the
non-secrets as environment variables (D115); the certificate is the vault's.

| Key | What it is |
| --- | ---------- |
| `Instance` | the authority host, trailing slash included |
| `TenantId` | the tenant's object id |
| `ClientId` | `finobo-api-customers`: the token audience, the scope's App ID URI and the Graph client |
| `Domain` | the tenant's primary domain, the native-authentication path segment |
| `NativeClientId` | `finobo-web-customers`, the public client the API acts as |
| `GraphCertificate` | base64 PKCS#12, from the vault |

The scope is built from `ClientId` rather than configured separately:
`openid offline_access api://{ClientId}/Finobo.ReadWrite`.
Dev, staging and prod each have a tenant, and their values sit side by side in
`bicep/modules/entra-customers.bicep` and in
[the recorded values](../../setup/entra-tenant-setup.md#recorded-values). A blank value reads as
absent in the startup check, and a revision refuses to start rather than serve an API whose every
login is a 500.

The section is all-or-nothing at registration: present and incomplete throws, naming the
five keys, so a deployment mistake cannot become a 500 on the first sign-in. `Entra:Staff`, the
workforce tenant's section, is optional; no environment configures it (D125, D133).

## The tests

| Layer | What it can prove |
| ----- | ----------------- |
| `UnitTests/Identity/` | the classifier over every status, and the native-authentication clients against a stub at the socket |
| `ContractTests/Auth/` | the real `JwtBearer` pipeline against a synthetic tenant that signs its own tokens. The issuer is named exactly, because `AadIssuerValidator` fetches the tenant's document over a client of its own and cannot reach an invented tenant |
| `ContractTests/Auth/EntraLiveTenantTests.cs` | the real issuer, rotation, revoke, backdate and refusals, against the dev tenant |

The live tests are opt-in with `FINOBO_ENTRA_LIVE=1` and read the certificate out of
`kv-dev-plat-finobo` through `DefaultAzureCredential`. Unset, all eighteen skip and nothing reaches
the network. Fifteen need no mailbox: they create a `live-` customer over Graph, or none, and delete
it in a `finally`. Three need the code Entra builds, which on dev reaches the mailbox through the
Entra mail router ([`email.md`](email.md#the-entra-mail-router)), so they also need
`FINOBO_ENTRA_LIVE_MAILBOX` and `FINOBO_ENTRA_LIVE_CODE_FILE`: the test polls that file for the code
a person reads from the mailbox, and deletes the account afterwards (D144).