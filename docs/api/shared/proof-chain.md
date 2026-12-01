# The onboarding proof chain

The credential a caller has **before** there is an account: two signed cookies that carry a
phone number the caller has shown they hold. It spans otp, onboarding and meetings, so it
belongs to no module page.

```mermaid
flowchart TD
    Send(("POST /otp/send")) --> Mint["OnboardingProofCodec.Write<br/>purpose: otp_challenge"]
    Mint --> Body["challengeToken in the response body"]
    Body --> Web["apps/web sets finobo_otp_challenge"]
    Web --> Verify(("POST /otp/verify"))
    Verify --> Read["ReadChallenge: signature, then purpose,<br/>then phone, codeHash and exp"]
    Read -- "forged, wrong purpose, or bad shape" --> Null["null: the endpoint answers as if there were no challenge"]
    Read --> Match["The submitted code's digest against codeHash"]
    Match --> Issue["Write, purpose: phone_verified"]
    Issue --> Web2["apps/web sets finobo_phone_verified"]
    Web2 --> Guarded(("A route declaring<br/>RequirePhoneVerifiedProof"))
    Guarded --> Guard["PhoneVerifiedProofRequirementHandler"]
    Guard -- "cookie absent, forged, or expired" --> F403["403 forbidden<br/>Phone verification required"]
    Guard --> Ctx["IPhoneVerifiedProofContext established"]
```

**This API sets no `finobo_*` cookie itself.** It mints a token into a response body and reads
one out of a request cookie; `apps/web` owns the `Set-Cookie`. The two cookie names are
therefore a wire contract, declared on the other side in
`packages/api-contracts/shared/onboarding-cookies.ts`. A typo on either side refuses every
pre-account caller and fails no build, which is why `PhoneGuardTests` compares both names and
both purpose strings against that file.

## The scheme

`payload + "." + base64url(HMAC-SHA256(secret, payload))`, where the payload is a JSON object
with `purpose` written **last**. One class serves both tokens, because they are one scheme
that differs by a single field, and a second implementation would be a second chance to get
the bytes wrong.

`apps/web` signs and verifies the same cookies with Node's `crypto`, so three details are
byte-level agreements with that runtime rather than choices. Each breaks cross-runtime
verification silently if it is "tidied":

| Agreement | Why |
| --------- | --- |
| **Key order is the contract** | `JSON.stringify` emits insertion order and the web spreads `purpose` last. Both payloads are built by one private writer, so a reordering cannot reach one copy and miss the other |
| **`UnsafeRelaxedJsonEscaping`** | `JSON.stringify` escapes none of what .NET's default encoder escapes (`<`, `>`, `&`, `'`, `+`, non-ASCII), and anything stricter signs different bytes |
| **Unpadded base64url** | what `digest('base64url')` emits |

`packages/api-contracts/shared/onboarding-proof.vectors.json` holds all of it to Node's
output. **The vectors are the specification, and the C# implements them.** Two vectors are
robustness pins rather than real traffic: a payload carrying a dot, and one carrying a
non-ASCII character. No real payload has either, but the token is split on the **last**
separator, and that rule has to hold against hostile input and against a field added later.

## `purpose` is why the OTP step cannot be skipped

Without the purpose check, a **challenge** token, which a caller holds legitimately after
merely asking for a code, would be a valid **phone-verified** token, and every route behind
`RequirePhoneVerifiedProof` would be reachable without entering a code. The reader verifies
the signature first, then refuses a payload that does not declare the purpose it was asked
for.

**Genuine and still-good are two questions.** The codec answers only whether a token is
genuine; the expiry is the caller's to judge. `OtpChallenge.ExpiresAt` comes back on an
expired token, so expiry is the caller's call — `POST /otp/verify` answers it like no
challenge on purpose, and a forged token is indistinguishable from none. `exp` is read as a
**double**, because the contract says `z.number()`, and converted through milliseconds. The
set of values .NET accepts is a strict subset of what Zod accepts, which is the fail-closed
direction.

## The secret

The chain signs with one shared value, and it has to equal the `ONBOARDING_PROOF_SECRET` that
`apps/web` reads, because both sides sign and verify the same cookies. **A mismatch fails no
startup anywhere**: every onboarding token silently reads as forged.

- **The name does not travel.** This host binds `OnboardingProof:Secret`, so the environment
  variable is `OnboardingProof__Secret`; `ONBOARDING_PROOF_SECRET` binds nothing here.
- **In Development and Test only, the trusted-proxy secret stands in**, so a local stack runs
  on one secret. Elsewhere one value would span two unrelated trust boundaries.
- **With no secret, `AddOnboardingProof` registers nothing**, and a route declaring the proof
  guard fails loudly on its first request. Refusing to start would be safer, but `dotnet build`
  boots this host in Production to emit `openapi.json`
  ([host construction](../reference/cross-cutting.md#host-construction-runs-during-dotnet-build)).
  A vault-backed revision cannot start without it: the startup check requires the secret, at
  least 32 characters long.

## Worth knowing

- **A proof token in a `Cookie` header has to be percent-encoded**, as `apps/web` sends it. The
  payload half is raw JSON, and `"` and `,` are not legal in a cookie value: sent raw, the
  framework drops the cookie, and the guard answers 403, which looks like a forgery. The test
  hosts that send a real token (`PipelineCompositionTests`, `LiveOnboardingHost`) encode it
  with `Uri.EscapeDataString`.
- **The web still verifies the proof itself.** D87 decided to move that check behind an API
  call, so the secret would have one holder. It is not built: `apps/web/src/lib/auth/onboarding-proof.ts`
  checks the HMAC with Node's `crypto`, and `apps/web/src/lib/env.ts` reads the secret.
- **The challenge cookie is an endpoint's input, not a credential.** `POST /otp/verify` reads
  `finobo_otp_challenge` itself, because it says what the caller is answering. Only
  `finobo_phone_verified` is a guard's business.
- **Three ports, one implementation.** `IOtpChallengeCodec`, `IPhoneVerifiedProofReader` and
  `IPhoneVerifiedProofWriter` have different callers: everything guarded reads a proof, and
  only the OTP module mints one. They resolve to a single instance, registered as a built
  object so `ValidateOnBuild` has nothing to construct.
