# Bruno collection

Hand-testing for every public route on `apps/api`: every operation in
`apps/api/openapi.json` has a request file here. Locally the host is
`http://localhost:4001` with **no `/api` prefix**. A URL copied from elsewhere
is usually wrong on both counts.

Dev and staging, previews included, accept calls only from the company VPN, so connect to it
before pointing Bruno at one of them.

Per-request detail lives in each file's `docs` block. This page is only how to
open the collection and get a session.

## Open it

1. From `apps/api`: `dotnet run --project src/FinoboPlatform.Api`.
2. In Bruno: **Open Collection** and select `apps/api/bruno`.
3. Pick the **Local** environment.
4. Run **Health**. 200 means the host is up.
5. Fill in `userEmail` and `userPassword`, then run **Auth / Login**. It stores
   `accessToken` and `refreshToken`. **Auth / Sign out all** clears them and revokes
   every session of the account, so log in again before the next authed request.

## Against a preview

Pick the **Preview** environment and set `prNumber` to the pull request's number. That is the
only value that changes from one preview to the next. The URL is the one in the preview comment
on the pull request. The VPN is required, as above.

Values typed into **Local** do not carry over to **Preview**. Every preview deploy empties the
preview's database. The preview scales to zero, so the first call after a pause is slow.

If dev's Container Apps environment is ever recreated, its domain changes. `baseUrl` in
`environments/Dev.bru` and `environments/Preview.bru` is the line to update in each.

## Against dev

Pick the **Dev** environment. The VPN is required, as above.

Dev scales to zero, so the first call after a pause takes about 30 s.

`POST /onboarding/lead` queues a real lead to the HubSpot sandbox, but only when
`marketing_information` is granted.

## Against staging

Pick the **Staging** environment. `baseUrl` is staging's API hostname, `https://api.beta.finobo.dk`,
and the VPN is required, as above.

Staging has its own Entra customers tenant, so an account made on dev does not exist here and a
sign-up mails its code from staging's tenant. Staging writes leads to the same HubSpot sandbox
portal as dev, so `POST /onboarding/lead` and booking behave as on dev and never reach sales.
Values typed into **Dev** do not carry over to **Staging**.

## What you fill in

`vars` holds three shared constants. **Every value a person types or a script
captures is a `vars:secret` name** — not for secrecy, but because that is the
only slot Bruno will not write a value into. `@usebruno/lang` serializes a plain
variable as `name: value` and a secret one as the bare name, and the desktop app
saves as you edit, so anything typed into a plain `vars` entry turns up in
`git diff`. The pinned CLI 4.1.0 writes back as well: a script's `bru.setEnvVar`
lands in `environments/Local.bru` as `name: value`, even for a name the file never
declared, unless that name is in `vars:secret`. `--env-var` overrides are not written.

**You set these:**

| Variable | When |
| --- | --- |
| `funnelPhone` | Before the funnel. A Danish mobile you own. |
| `funnelEmail` | Before the funnel. **It has to be an address you can read**: the identity tenant mails the eight-digit code that finishes the registration to it, and there is no way past that step without it. A `+` is accepted on `finobo.dk` only, so reuse one inbox as `name+tag@finobo.dk`. |
| `signupCode` | Every funnel run, at step 5, and for **Auth / Confirm signup**. The eight digits the identity tenant mailed. |
| `otpCode` | Every run, at funnel step 2. |
| `updateEmailTo` | Only for **Auth / Update email**. Unset, that request answers **401**, not a validation 400 — its guards run before model binding. |
| `emailChangeCurrentCode` | The six digits **Auth / Update email** mailed to the account's current address, for **Auth / Confirm current email**. `emailChangeFlowId` beside it is filled in by Update email's post-response script. |
| `emailChangeCode` | The six digits **Auth / Confirm current email** mailed to the new address, for **Auth / Confirm email change**. |
| `updatePhoneTo` | Only for **Auth / Update phone**. A Danish mobile you own; the code is texted to it. `phoneChangeFlowId` beside it is filled in by that request's post-response script. |
| `phoneChangeCode` | The six digits **Auth / Update phone** texted to the new number, for **Auth / Confirm phone change**. |
| `updatePassword` | Only for **Auth / Update password**. Used for both `password` and `confirm`. After the funnel, copy it into `userPassword` so Login can sign in as the funnel account. |
| `resetCode` | The eight digits **Auth / Forgot password** had the identity tenant mail, for **Auth / Confirm password reset**. `resetFlowId` beside it is filled in by that request's post-response script. |
| `resetPassword` | Only for **Auth / Confirm password reset**. Used for both `password` and `confirm`, and it is the shortest way to a password you know. |
| `userEmail`, `userPassword` | Only for the login account. |
| `inviteEmail` | Before **Household / Create invite**. An address that is not Adult 1's. |
| `inviteToken` | Before **Household / Resolve invite**, **Household / Accept invite** and **Auth / Signup with invite**. Pasted from the invite mail. |

**These set themselves** — from post-response scripts:

| Value | Written by | Cleared by |
| --- | --- | --- |
| `accessToken`, `refreshToken` | Login, Confirm signup, Confirm password reset, Refresh session, Confirm account, Update password | Sign out all, Signup, Signup with invite |
| `signupFlowId` | Signup, Signup with invite, Create account | Confirm signup, Confirm account |
| `resetFlowId` | Forgot password, for every address it is given | Confirm password reset |
| `otpChallengeToken` | Send OTP, and again by Verify OTP on a wrong code | — |
| `phoneVerifiedToken` | Verify OTP | — |
| `addressSlug` | Search addresses, from `suggestions[0].id` | — |
| `meetingStartsAt` | Get slots, from `slots[0].startsAt` | — |

**These already have values:** `baseUrl`, `userFirstName`, `userLastName`,
`inviteFirstName`, `inviteLastName`.

**Household / Create invite** is how you check the invite mail. Login as Adult 1,
set `inviteEmail` to an address that is not theirs, and send. **204** means the
mail left (or, in Development with no Resend key, was logged with the landing
link). The token is only in that mail — paste it into `inviteToken` for
**Resolve invite**, **Signup with invite** and **Accept invite**. A real send needs `Resend:ApiKey` and `Resend:From`
(`development@beta.finobo.dk`) on the host, plus `Auth:WebAppUrl` so the link
has a destination. **Get household** afterwards shows `invite` with the address
and expiry, still no token.

Every `url:` is `{{baseUrl}}`,
and `Onboarding / Confirm account` is what gives the funnel its session.

## Two sessions

Either session reaches every authed route; what differs is the data behind it.

| Session | How you get it | What it reads back |
| --- | --- | --- |
| Login (`userEmail` / `userPassword`) | **Auth / Login**, **Auth / Confirm signup**, or **Auth / Confirm password reset** | The account's own rows; a **Confirm signup** account has no phone, loans or result |
| Funnel | The walk below | The case the wizard persisted: the phone, the loans and a calculator result |

**401** means there is no bearer token at all.

The funnel account is finished with a random password nobody is told, so
**Auth / Login** cannot sign in as it — **Onboarding / Confirm account** is where
its session comes from, and **Auth / Forgot password** plus **Auth / Confirm password
reset** is how it gets a password you know.

## Onboarding funnel

Six steps, in order. Four are requests; the other two leave Bruno, and both are
somebody reading a message.

1. **Otp / Send OTP**. Put a Danish mobile you own in `funnelPhone` (`+45` plus
   eight digits). 400 until that slot is valid.
2. Read the four-digit code into `otpCode`. With InMobile unset, the API log
   prints `SMS (dev stub — not sent) … Din Finobo kode er 7139.` With both
   InMobile credentials set, the code goes to the handset and is not logged.
3. **Otp / Verify OTP**. Stores `phoneVerifiedToken`.
4. **Onboarding / Create account**. 202 with a `flowId`, which its script stores.
   The case is persisted against a person row with **no login**, and the identity
   tenant mails an eight-digit code to `funnelEmail`. A **409** here means that
   address already has an account.
5. Read the eight digits out of that mailbox into `signupCode`. Nothing can do
   this for you: the code is the tenant's and it goes to real mail.
6. **Onboarding / Confirm account**. 201. The account is created, linked to the
   case, and the session is stored. **Onboarding / Get result** then answers 200
   with a `result` array.

**A run that stops at step 4 leaves the wizard open.** The completion stamp is
step 6's, so `platform.assert_onboarding_person_writable` still permits the four
onboarding writes and the same customer can walk the funnel again. The person row
and everything the wizard wrote are kept either way.

**Shortcut after step 6:** fill `updatePassword`, then run **Auth / Update
password**. That sets a password on the funnel account. Copy the same value into
`userPassword` and set `userEmail` to `funnelEmail`. After that, **Auth / Login**
signs in as the funnel account. **Without** step 6's session, the same end is reached
by **Auth / Forgot password** and **Auth / Confirm password reset** — one more mailbox
read, and no session needed to start it.

**To run the funnel again:** use a fresh `funnelPhone` and `funnelEmail`. Nothing in
this collection frees either any more — the account lives in the identity tenant, so
freeing an address means deleting it there.

## Mail and SMS

These six send real mail whenever you run them: **Auth / Signup**, **Auth / Verify
email**, **Onboarding / Create account**, **Auth / Update email** (to the current address
only), **Auth / Confirm current email** (to the new address) and **Auth / Forgot password**
(only for an address the identity tenant holds an account for — it answers 202 either way).

There is no local mail catcher: the identity tenant's mail never touches the local
stack at all, and the two messages this API sends itself go to Resend over HTTP. **There is no way to
finish a registration without reading a mailbox** — that is the cost of the code,
and it is why `funnelEmail` has to be an address you own.

**Two senders, not one.** The two registration codes and the password reset's come from
the **identity tenant**, which mails them itself and needs nothing configured here.
Update email and Confirm current email are the only ones the API sends: they call Resend over HTTP with
`Resend:ApiKey`, and leaving that key empty makes a local host log the message —
subject and body, so the code is on stdout — instead of sending it. See
`docs/api/shared/email.md`.

**Auth / Verify email** re-mails the code of an open registration, so it needs a
`signupFlowId` and no session at all. Once the registration is confirmed there is
nothing to resend and it answers 400.

**Otp / Send OTP** and **Auth / Update phone** are the only SMS. Leave `InMobile:ApiKey` empty
unless `funnelPhone` and `updatePhoneTo` are numbers you own. Nothing rejects a number for being used before:
no column holding one is unique, and **Create account** writes the `platform` tables
and the identity tenant and reads neither. The address is the one that collides — a
`funnelEmail` the tenant already holds an account for is the **409** at step 4.

## If the host will not start

`password authentication failed for user "finobo_app"` means the role has no
password. The host never listens, so every Bruno request looks like a connection
error. Every `pnpm dev:reset` wipes the Postgres volume, and the password with it.
Export `FINOBO_APP_PASSWORD` before `pnpm dev:infra` or `pnpm dev:reset` and the script
sets it, or set it by hand as `postgres`:

```sql
alter role finobo_app with password 'the Password= value from your connection string';
```

Do not add `login`. `pg_roles` always shows `'********'` even when there is no
password; check **`pg_authid.rolpassword`**. Full local setup:
[`docs/setup/local-configuration.md`](../../../docs/setup/local-configuration.md).

## Configuration

Copy `appsettings.Development.example.json` to the gitignored
`appsettings.Development.json` and fill in the values
[`docs/setup/local-configuration.md`](../../../docs/setup/local-configuration.md) lists. What
each one costs this collection when it is missing:

| Key | If missing |
| --- | --- |
| `OnboardingProof:Secret` (or `TrustedProxy:Secret` in Development or Test) | both **Otp** routes 500 |
| `Entra:Customers:GraphCertificate` | the host does not start in Development, so every request is a connection error. The error names the key and the command that fetches it |
| `Raadtilbolig:CognitoClientSecret` | both **Address** routes 502 (a provider outage or a bad `slug` look the same) |
| `InMobile:ApiKey` | leave empty until `funnelPhone` is a number you own |

The schema runner's development seed inserts a `hubspot_sync` service token whose
plaintext is `test-service-token`. No request here needs it: no route requires a
service token, so it authenticates nothing and belongs in no variable. Minting and
rotation are in [`docs/service-tokens.md`](../../../docs/service-tokens.md).

## CLI

From this directory: `bru run "Health.bru" --env Local`.

Read the **first stdout line** for the status (`Person/Get person (401 Unauthorized)`).
The summary table and the exit code both report PASS / 0 for a 401 or a 502,
because these requests have no assertions. `--reporter-json` is fine;
`$?` is not. Values from `vars:secret` are masked as `********` in that JSON.

## Keep it in sync

An endpoint change updates the matching `.bru` file in the same commit. Paths
come from `apps/api/openapi.json`. What a request needs beyond the Bearer is in
that file's `docs` block. See the `api-bruno-sync` skill.
