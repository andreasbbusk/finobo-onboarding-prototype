# otp

The pre-account funnel's first step: issue a four-digit code, and turn a correct one into
proof that the caller holds the number. The prototype sends no SMS: with `Otp:FixedCode` set, every
code is that value ([the fixed code](#the-fixed-code)). Two endpoints, no session and no database. The whole
state of a challenge is a signed cookie on the caller's browser, and the only server-side state
is a per-number counter in process memory.

```mermaid
flowchart TD
    Send(("POST /otp/send")) --> DayRead["Read the 24 h counts:<br/>4 codes or 10 guesses already?"]
    DayRead -- "yes" --> D429a["429 daily_limit_reached"]
    DayRead -- "no" --> Quota["Count a code in 5 min:<br/>more than 3?"]
    Quota -- "yes" --> R429a["429 too_many_requests"]
    Quota -- "no" --> Daily["Count a code in 24 h:<br/>more than 4?"]
    Daily -- "yes" --> Undo["Give that 24 h count back"]
    Undo --> D429a
    Daily -- "no" --> Sign["Sign the challenge:<br/>phone, keyed digest of the code, exp"]
    Sign --> Sms["ISmsClient: LoggingSmsClient<br/>logs the message"]
    Sms --> Ok(("200 sent, challengeToken"))

    Verify(("POST /otp/verify")) --> Cookie["Read finobo_otp_challenge"]
    Cookie -- "absent, forged or expired" --> V400["400, invalid or expired"]
    Cookie --> GuessRead["Read the 24 h guess count:<br/>10 already?"]
    GuessRead -- "yes" --> D429v["429 daily_limit_reached"]
    GuessRead -- "no" --> Window["Count a guess in 5 min:<br/>more than 5?"]
    Window -- "yes" --> V429["429 too_many_requests"]
    Window -- "no" --> Day["Count a guess in 24 h:<br/>more than 10?"]
    Day -- "yes" --> D429v
    Day -- "no" --> Hash["Keyed digest of the code<br/>against the challenge digest"]
    Hash -- "matches" --> Clear["Clear both guess counts"]
    Clear --> VOk(("200 verified, phoneVerifiedToken"))
    Hash -- "differs, 10th guess in 24 h" --> D429v
    Hash -- "differs, 5th guess in 5 min" --> V429
    Hash -- "differs, guesses remain" --> Refresh["400 carrying a re-signed challenge"]
```

Both routes are unguarded, because the caller has no account yet. The per-IP limits (`otpSend`
and `otpVerify`, [rate limiting](../shared/rate-limiting.md#the-policies)) and the per-number counters stand in for a credential.

| | |
| --- | --- |
| A code stays verifiable | 5 minutes |
| Codes per number in that window | 3 |
| Codes per number in 24 hours | 4 |
| Wrong guesses per number in 5 minutes before it locks | 5 |
| Wrong guesses per number in 24 hours before it locks | 10 |
| The phone-verified proof is accepted for | 1 hour |

These are constants in `OtpPolicy`, not configuration: changing one is a security decision and
should arrive as a reviewed code change. The five minutes is also the window the short counters
age out over, and nothing records why the two should be the same number.

**Each number has a 5-minute and a 24-hour counter of each kind.** The 5-minute windows reset all
day, so on their own they allowed about 1,440 guesses a day at a four-digit code, roughly a 13 %
chance a day of proving a stranger's number, and 864 messages a day to one number. Each window is
fixed: it opens when its counter is first charged and closes 5 minutes or 24 hours later. The
24-hour send window opens at the first send the 5-minute cap lets through, and nothing given back
moves it. A send's 24-hour count is given back, to the window it was counted in and only while
that window is open, when no message can have gone out: the 24-hour check itself refused the send, or
a provider refused it. `LoggingSmsClient` never refuses, so in the prototype only the first happens.
The 5-minute count is always kept.

A guess is counted in both windows before the code is compared, so a burst of concurrent guesses
gets no more compares than the caps allow. A correct code then clears both counts, so in practice
the caps count wrong guesses. A send or a guess refused by a 5-minute cap is not counted towards
the day, so tapping too early does not spend the day. Once a number's guesses for the day are
spent, send refuses too, because the code could not be verified. The 24-hour caps answer 429
`daily_limit_reached` rather than `too_many_requests`, because the wait is up to a day and a new
code does not lift it.

**Anyone who knows a number can lock it for 24 hours at a time,** by spending its codes or its
guesses, and can do it again each day. That is accepted: the cap has to hold whoever is asking,
or it does not bound guessing.

**The counters are per replica, and the API runs one.** `InMemoryOtpAttemptStore` is a singleton
behind one lock, so the quota is the configured number. Any restart starts every counter from zero,
the 24-hour ones too, and that is accepted. A second replica would multiply the quota, the same
trade-off N7 accepts for the HTTP limiter. `IOtpAttemptStore` is the seam for a shared store,
which would arrive as a second adapter. Its methods are synchronous, so a network-backed store
would need the port changed.

**The cookie carries the code's keyed digest, never the code.** The code comes from the
cryptographic generator, since it is the only secret in the pre-account flow. The caller holds
the challenge, so an unkeyed digest would hand them the code: a few digits are reversed offline
in a millisecond. `OnboardingProofCodec.Digest` is an HMAC-SHA256 under the proof secret,
prefixed with the challenge purpose so a digest can never pass as a token signature. Anyone
holding that secret can already mint a phone-verified proof, so it reveals nothing new. The HMAC
covers the challenge's phone and `exp` as well as the code: a caller can send codes to their own
phone and note each digest beside its code, and a digest of the code alone would make that table
read the code out of any other number's challenge on the first try. The comparison is plain
string equality because the caller already holds the digest.

**One message for four causes.** A missing, forged or expired challenge and a wrong code all
answer 400 `Invalid or expired verification code`, so a caller cannot find out which numbers
have a code outstanding. The wrong-code 400 carries the re-signed challenge in `details`, so the
web can refresh its cookie and let the user try again.

**Verify takes no phone.** The number in the proof comes from the signed challenge, so a caller
cannot prove one number and have another marked verified.

## The fixed code

`Otp:FixedCode` is read at startup (`OtpModuleStartup`). It must be exactly four digits, or the host
refuses to start, so a code the verify request would refuse can never be configured.

| `Otp:FixedCode` | The code a send issues |
| --- | --- |
| four digits | that value, for every number and every send |
| unset or blank | a random four-digit code from the cryptographic generator |

The code is still put through the whole chain. The challenge cookie carries its keyed digest, the quotas
count, and a wrong guess locks the number, so the tester must type the code. Only the delivery is
missing.

## Sending the message

`AddPlatformSms` (`SmsStartup`) registers one client, `LoggingSmsClient`, in every environment. It logs
the message body, the code included, and the recipient masked (`MaskedPhone`), and reports the message
delivered. So a send never fails for want of a provider, and without `Otp:FixedCode` the log is where a
tester reads the random code.

## Worth knowing

- The challenge and the proof are signed by `OnboardingProofCodec`
  ([`proof-chain.md`](../shared/proof-chain.md)). A host with no proof secret registers no codec,
  so these routes fail to resolve rather than run unsigned.
- `SendOtpRequest` is a strict request object, as each loan kind is, so the API refuses an
  unknown key as the generated `strictObject` does. An unknown key is refused while the body is
  read, with a 400. Its `details` names an identifier-shaped key by JSON path,
  `{"$.bogus":["Invalid"]}`, and answers `$` for any other key. The rule stays on this DTO: most
  other contract objects accept unknown keys, so an app-wide setting would refuse bodies the
  contract allows.
- Verify captures no PostHog event. `onboarding_lead_submitted_initial` fires on
  `POST /onboarding/lead` ([`onboarding.md`](onboarding.md)).
  When `lead.contact.consents` grant `marketing_information`, by the rule `/onboarding/lead` uses,
  the number from the challenge, never `lead.contact.phone`, is also handed to the HubSpot upload under
  `lead.contact.email`, which the prototype's `NullHubSpotUpload` drops. The response is the same
  either way, and the rest of the lead is validated and discarded.
- The digest is hex for no recorded reason. Changing the encoding would invalidate every
  challenge cookie in flight.
