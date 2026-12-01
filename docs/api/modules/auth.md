# auth

The endpoints over the Entra tenant: register, sign in, refresh a session, sign out every
device, and change the email, the phone or the password. What the module decides is which failures
escalate, which credential each route insists on, and where the session tokens may live.

Every route reaches the tenant ([`entra.md`](../shared/entra.md)) except `GET /auth/me`, which
answers from the access token and the person row, the first two email-change steps, which mail
codes, and the phone change, which texts one. The flows
that take more than one request have their own pages: [registration](auth-registration.md),
[password change](auth-password-change.md) and [password reset](auth-password-reset.md).

## The endpoints

| | Credential | [Rate limit](../shared/rate-limiting.md#the-policies) | Answers |
| --- | --- | --- | --- |
| `POST /auth/login` | none | `login` | 200, user + session |
| `POST /auth/signup` | none | `signup` | 202 `{ flowId }` |
| `POST /auth/signup/invite` | none | `signup`, its own bucket | 202 `{ flowId, masked_email }` |
| `POST /auth/signup/confirm` | none | `confirmSignUp` | 201, user + session |
| `POST /auth/verify-email` | none | `verifyEmail` | 204 |
| `POST /auth/forgot-password` | none | `forgotPassword` | 202 `{ flowId }`, for every address |
| `POST /auth/forgot-password/confirm` | none | `confirmPasswordReset` | 200, user + session |
| `POST /auth/refresh` | none | **none** | 200, user + session |
| `GET /auth/me` | session | none | 200 `{ user: { id, email } }` |
| `POST /auth/signout/all` | session | none | 204 |
| `PATCH /auth/email` | session | `updateEmail`, per account | 202 `{ flowId }` |
| `POST /auth/email/confirm-current` | session | `confirmEmailChange`, per account | 202 |
| `POST /auth/email/confirm` | session | `confirmEmailChange`, per account | 204 |
| `PATCH /auth/phone` | session | `updatePhone` | 202 `{ flowId }` |
| `POST /auth/phone/confirm` | session | `confirmPhoneChange` | 204 |
| `PATCH /auth/password` | session | none | 200, user + session |

The credential sets differ, so every route declares its own. `AuthGuardContractTests` pins the
guard map and `RateLimitingTests` pins the limits, so a guard or a limit that appears or
disappears fails a test.

**`POST /auth/refresh` is not rate limited, and nothing recorded justifies it.** The web's
transport sends the client-IP header on this call like every other
(`apps/web/src/lib/api/configure-transport.ts`), so a limit is possible. As it stands, anyone
can post refresh tokens without limit, and each well-formed attempt reaches the tenant's token
endpoint.

## Which failures escalate

Every tenant and Graph call passes its failure through `IdentityFailureClassifier` before the
route applies its own answer, refresh included. A provider that answers 5xx or not at all is a
502, which reaches Sentry. A provider 429 stays a 429. Only a refusal becomes the route's own
400, 401 or 409, so a tenant outage shows up as 502s instead of signing customers out.

`POST /auth/login` answers every client-side refusal with `Invalid email or password`, so it
cannot be used to test whether an address has an account. `POST /auth/signup` is the exception:
an address that already has an account is a 409, because that is the question the call asks.

## Sign-out

Signing out in `apps/web` deletes this device's `finobo_at` and `finobo_rt` cookies and calls no
endpoint, so other devices stay signed in (D178). Entra has no per-device revoke, so this revokes
nothing. A copied access token works until its `exp`, about 76 minutes (D152). A copied refresh
token has no such bound: refresh carries no guard, so the revocation floor never applies to it,
and each refresh hands out a new token. It works until something revokes the account's sessions:
signing out all devices, a password change or a password reset.

`POST /auth/signout/all` makes two writes: Graph `revokeSignInSessions`, which ends every
refresh token, then the [revocation floor](../shared/auth-guards.md#the-revocation-floor),
which refuses the access tokens the revoke leaves valid. The floor comes second, so no refresh
can mint a token in between that the floor would accept. A refused revoke is a 500 and raises
no floor. Nothing in `apps/web` calls this route yet.

## The email change

Entra has no ownership proof for a changed address, so the platform mails its own codes
(D146), and proves the current address before the new one, so a hijacked session alone cannot
move the account (D189). `PATCH /auth/email` replaces the caller's open change, mails six digits
to the address the account holds and answers 202 with the flow id, which the web keeps in the
`finobo_ec` cookie. `POST /auth/email/confirm-current` redeems that code, then mails a second
six digits to the new address and answers 202 with no body. `POST /auth/email/confirm` redeems
the second code, writes the new sign-in identity over Graph, mirrors it onto `platform.person`
and spends the flow. Each confirm charges one attempt and compares the code's digest; a correct
code refunds its charge, so only a wrong code costs one of a stage's five attempts. The
sequence, the codes' numbers and the mail port are in [`email.md`](../shared/email.md).

| What failed | Answer |
| --- | --- |
| the address is the one the account already holds (any case) | 400, `That is already your email address` |
| Resend would not take either mail | 502, and the flow row expires unused |
| a wrong code, an expired, spent or unknown flow, another account's flow, a code presented at the other stage's step | 400, `Invalid or expired code` |
| Graph refused the address | 409, `Email is already in use`, with Graph's own code in the log |

The one 400 stops a caller from telling a live flow from a dead one. The 409 comes only after
the caller has read a code from that mailbox, so it reveals nothing a password reset would not.

## The phone change

A signed-in caller adds or changes their phone with a code texted to the new number (D190). The
current number is not proved first, and nothing comes from onboarding: no `/otp/*` and no
phone-verified proof. `PATCH /auth/phone` replaces the caller's open phone change, texts six
digits to the new number and answers 202 with the flow id. `POST /auth/phone/confirm` redeems it
and answers 204. The code, the 15-minute expiry, the five-attempt policy and the redeem steps are
the email change's (`ContactChangeCode`, `ContactChangePolicy`, `ContactChangeRedemption`), so only
a wrong code costs an attempt. The flow is a `phone_change` row in `platform.auth_flow`: the new
number in `subject`, the code's digest in `secret_hash`. The SMS goes through `ISmsClient`, and the
row is written before the send.

Confirm runs in one backend-scope transaction, because the `authenticated` role cannot write
`phone`. It locks the person row (`for no key update`), deletes the charged flow first and writes
only if that delete removed it. Then it sets `phone` and `phone_confirmed_at` to the database
clock and deletes the person's other open phone changes. `PATCH /person` cannot write the phone.

| What failed | Answer |
| --- | --- |
| the number is the one on file and that phone is confirmed | 400, `That is already your phone number` |
| the account has no person row when the change starts, or the row goes away after the code was checked | 404, `No person on this account to change the phone number for` |
| the provider would not take the SMS | 502, and the flow row expires unused |
| a wrong code, an expired, spent or unknown flow, another account's flow, an account with no person row (it has no flow either), a restart or another confirm that spent the flow first | 400, `Invalid or expired code` |

A number on file that was never confirmed can be proved by the same number. Any Danish number can
be texted, limited only per IP ([`rate-limiting.md`](../shared/rate-limiting.md)).

## Plus addresses are refused

A `+` before the last `@` lets one inbox open any number of accounts, so `PlusAddressPolicy`
(`Core/Auth/PlusAddresses/`) refuses it: always in Production, and elsewhere unless the domain is
exactly `finobo.dk` (any case; `beta.finobo.dk` does not count), because local development and
every preview share one tenant and test sign-up with `name+pr…@finobo.dk`.
`PlatformPlusAddressPolicyStartup` picks the mode from the environment once, at startup. The
rule depends on the environment, so it is not in `Email.Pattern` and `openapi.json` does not
carry it.

`signup`, `signup/invite`, `PATCH /auth/email` and `POST /onboarding/create-account` refuse before anything is
written or mailed. The lead on `POST /otp/verify` is not checked: that route proves the phone,
and the lead is discarded, so the address is refused when `create-account` sends it. `login`
refuses after the token exchange and before the person row is provisioned, on the address that
would be provisioned: the token's `preferred_username`, or the typed address when the token
carries none. An account made through the tenant's own sign-up therefore gets no person row and
no session. A refusal is the usual `Request validation failed` 400, with `details` keyed `email`.

## Worth knowing

- The session survives an email change. `GET /auth/me` reads the address from the person row,
  not from the token's `preferred_username` (D149).
- Session tokens travel in the response body and never as a cookie. `apps/web` sets its own
  httpOnly cookies, and `AuthEndpointTests.No_auth_endpoint_sets_a_cookie` holds that.
- `auth_logged_in` and `auth_signed_up` are keyed on the account id, the distinct id the web's
  own PostHog SDK uses, so both halves of a funnel land on one person.
- `expiresAt` is nullable in the contract, and nothing records what a client should do with a
  null.
- The five session responses (`LoginResponse`, `RefreshResponse`, `UpdatePasswordResponse`,
  `ConfirmSignUpResponse`, `ConfirmPasswordResetResponse`) are identical records on purpose, and
  `AuthUser.Id` is a `string` on purpose: a shared record would publish one `$ref` where the
  contract declares five schemas, and a `Guid` would publish `format: uuid`, which orval makes
  `.uuid()` — stricter than the contract.
