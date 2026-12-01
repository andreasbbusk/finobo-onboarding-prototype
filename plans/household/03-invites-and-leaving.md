# PLAT-400 — Invites and leaving

Copy `[ServiceTokenSecret.cs](../../apps/api/src/FinoboPlatform.Core/ServiceTokens/ServiceTokenSecret.cs)` (`Generate` + `Hash`) and `[service_token.token_hash](../../apps/api/tools/FinoboPlatform.Migrator/Sql/Schema/20260710120000_service_token.sql)`: mint a raw token, store only SHA-256 hex, put the plaintext in the email URL once. The token never appears in a response.

Depends on PLAT-273 and PLAT-251 (Adult 2 row + economy must exist so accept can bring income over). Children (252) are not required; accept still deletes leftover placeholder children with the old household.

**Done when:** Adult 1 can send, revoke and (the invitee) accept an invite; the invite email lands on a page with an Accept button; Adult 2 joins bringing their data; a logged-in adult can leave. GET's `invite` key is no longer always `null`.

## Closed decisions

- **Lifetime.** `expires_at = created_at + InviteTtl`. Default **1 day**, named `HouseholdFieldRules.InviteTtl`. Accept of an expired invite is 4xx. The interval is configuration, not a SQL default: `Household:InviteTtl` (`Household__InviteTtl`), a `TimeSpan` (`"1.00:00:00"`). Bind it on `HouseholdOptions` with `HouseholdFieldRules.InviteTtl` as the default. Tests can shorten it without a migration.
- **One live invite.** Not a unique index. Send revokes any live row for the household (`revoked_at` and `accepted_at` both null), then inserts, under `FOR UPDATE` on the household. GET finds that same live row. Concurrent sends serialize on the household lock. `token_hash` stays unique — that is replay defence, not the live-invite rule.
- **Email lookup, then** `invited_person_id`**.** Every send (first invite, invite-again, or a resend button) looks up `person` by email **before** inserting the invite. Hit → that `person_id`, do not insert a person. Miss → one placeholder adult (email + first + last name) → that new id. There is **no** `invited_person_email` on the invite table. Five POSTs to the same email = **one** person, five invite rows (one live).
- **One filled email, one person.** Invite identity is `person.email`. Unique is **subtask 5**, not the invite-table migration (subtask 2): send writes the address onto a placeholder before `auth.users` exists. `handle_new_user` is `on conflict do nothing`, so a conflict on `auth_user_id` or on `lower(email)` skips the insert instead of failing signup. Signup-with-token then attaches `auth_user_id` to `invited_person_id`. The index is `lower(email)` where `email is not null`. Many rows may still have `email` null. Send lookup does not `OrderBy(created_at)` — that is not identity.
- **Re-issue is the same POST.** No `/invite/resend` route. A resend button calls `POST /household/invite` again: revoke the live row, **reuse** `invited_person_id`, new token / hash / `expires_at`, new mail.
- **Invite body is email + names.** `CreateInviteRequest` is required `email`, `first_name`, `last_name`. Job, dates and income stay on `PATCH /person/{id}` (or `POST /household/link` when Adult 2 is added without an invite). Names land on the person row only when send **creates** the placeholder; if the person already exists, the names are for the mail only.
- **Accept with no Adult 2 row.** Send always materializes `invited_person_id` (create, reuse, or replace the placeholder). Accept never inserts a new Adult 2 — it links that person. If the person was deleted, the invite goes with them (`ON DELETE CASCADE`) and accept is 4xx.
- **Mail is in this story.** Send persists the row **and** mails the landing link through Resend. The mail is plain and working, not a designed campaign. Copy the tone of `supabase/templates/*.html` (one heading, one paragraph, one link). Do **not** send this through GoTrue — those templates confirm an auth user. This mail is a household invite with our token.
- **Landing: login vs signup from the token, not a typed email.** An unauthenticated visitor on `/household/invite?token=` does **not** always go to login. Resolve the invite from the token (hash, look up the live row). If the invited person already has a login (`auth_user_id` set) → **sign in**, then return here with the token still in the query. If they do not (`auth.users` has no row for that address; the placeholder is not an account) → **signup**, then return here with the token. Do **not** add a public “does this email exist?” endpoint that takes an address the visitor typed — send lookup already forbids that. The token is what identifies the invitee. `person.email` on the placeholder does not count as “email exists”.
- **Accept does not require a confirmed phone.** The loan calculator and onboarding OTP still do. Send, revoke, leave, GET household and dashboard stay `RequireAuth` + `RequirePhoneConfirmed`. Accept is `RequireAuth` only: a signup from the mailed link must be able to join without walking the phone funnel. Implement in [§5](#5-post-householdinviteaccept) — landing (§4) still only routes login vs signup.
- **Invite is** `IInvite<TDraft>`**.** Household implements it. See [Invite as an interface](#invite-as-an-interface).

Artifact writes in this story — **send, accept, revoke, leave**. There is **no** decline route.


| Verb   | Path                       | Response | Why it is here                                                                 |
| ------ | -------------------------- | -------- | ------------------------------------------------------------------------------ |
| POST   | `/household/invite`        | **204**  | Send. Email + names. A second POST **revokes** the first and reuses the person |
| DELETE | `/household/invite`        | **204**  | Revoke. Invitee who later accepts is told it is gone                           |
| POST   | `/household/invite/accept` | **204**  | Accept. Invitee's data wins. Caller is not yet in the household                |
| POST   | `/household/leave`         | **204**  | Unlink the caller. Last logged-in adult cannot leave                           |


GET `/household` is how the UI sees the result. Invite send / revoke / accept / leave do **not** return `GetHouseholdResponse` — status code only.

The emailed link is **not** accept. It opens `{WebAppUrl}/household/invite?token={raw}`. That page has an **Accept** button. The button `POST`s `/household/invite/accept` with `{ "token": "<raw>" }`. Accept hashes the body token and looks up `token_hash`. Wrong token, expired, revoked, or already accepted → 4xx.

`InviteResponse` on GET: `email` (joined from the invited person — not stored on the invite), `expires_at`, `created_at`. **The token never appears in a response.**

## Invite as an interface

Invite is its own port. Household is the first implementation. A later invite (advisor, property, …) should be able to implement the same lifecycle without renaming this or stuffing household fields into it.

There is **no** Invite HTTP module and **no** `IHouseholdInvite`. Do not add Create / Revoke / Accept onto `IHouseholdService` — leave stays there (membership, not invite).

**Port** — `Core/Invites/Interfaces/IInvite.cs` (own folder, next to `Sms/` / `ServiceTokens/`, not under Household):

```csharp
public interface IInvite<TDraft>
{
    Task CreateAsync(Guid actorAuthUserId, TDraft invite, CancellationToken cancellationToken);
    Task RevokeAsync(Guid actorAuthUserId, CancellationToken cancellationToken);
    Task AcceptAsync(Guid actorAuthUserId, string rawToken, CancellationToken cancellationToken);
}
```

`TDraft` is the issue payload. Household's is `HouseholdInvite` (email + first + last name). A second invite brings its own type — it does not extend this one with flags.

**Household implements it**

- `HouseholdService : IHouseholdService, IInvite<HouseholdInvite>`
- Invite endpoints inject `IInvite<HouseholdInvite>`. GET / link / leave keep `IHouseholdService`.
- Register the class once, then both ports (same factory pattern as today's `IHouseholdService` — `ValidateOnBuild` still must not construct `HouseholdService` when `IHouseholdRepository` is missing):

```csharp
builder.Services.AddScoped<HouseholdService>(...);
builder.Services.AddScoped<IHouseholdService>(sp => sp.GetRequiredService<HouseholdService>());
builder.Services.AddScoped<IInvite<HouseholdInvite>>(sp => sp.GetRequiredService<HouseholdService>());
```

**What is reusable now, what waits**

Reusable in this story: the port, the token hash (`ServiceTokenSecret`), the Resend mailer, the landing URL shape (`{WebAppUrl}/…/invite?token=`).

Not reusable yet: `platform.household_invite` and `HouseholdRepository`. Store methods stay on `IHouseholdRepository`. Do **not** add `IInviteRepository` or a shared invite table until a second invite exists — that store would grow flags. Do **not** add `HouseholdRpc` or `create_household_invite` SQL functions.

| Copy this                                                                                                                                     | Household file                                                |
| --------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------- |
| `[MagicLinkRequest.cs](../../apps/api/src/FinoboPlatform.Api/Modules/Auth/Requests/MagicLinkRequest.cs)` (`[EmailAddress]` + `Email.Pattern`, required trimmed names) | `CreateInviteRequest.cs` (`email`, `first_name`, `last_name`) |
| `[UpdatePersonRequest.cs](../../apps/api/src/FinoboPlatform.Api/Modules/Person/Requests/UpdatePersonRequest.cs)`                              | `AcceptInviteRequest.cs` (token in the body)                  |
| `[GetHouseholdResponse.cs](../../apps/api/src/FinoboPlatform.Api/Modules/Household/Responses/GetHouseholdResponse.cs)`                        | add `Invite` (`InviteResponse` or `null`)                     |
| `[ISmsClient.cs](../../apps/api/src/FinoboPlatform.Core/Sms/Interfaces/ISmsClient.cs)` (own folder, not under a module) | `Core/Invites/Interfaces/IInvite.cs` — HouseholdService is the first implementer |
| `[ISmsClient.cs](../../apps/api/src/FinoboPlatform.Core/Sms/Interfaces/ISmsClient.cs)` + `[SmsStartup.cs](../../apps/api/src/FinoboPlatform.Infrastructure/Sms/SmsStartup.cs)` | `IEmail` in Core. Stand-ins via `EmailFactory` in Infrastructure. `ResendEmailClient` in Api |
| `[ServiceTokenSecret.cs](../../apps/api/src/FinoboPlatform.Core/ServiceTokens/ServiceTokenSecret.cs)`                                         | invite `token_hash` (SHA-256 hex, plaintext never stored)     |
| `[Get household.bru](../../apps/api/bruno/Household/Get%20household.bru)`                                                                     | send / revoke / accept / leave `.bru` files (status only)     |

`openapi.json` / `pnpm generate` is frontend's job. Do not make it a stop-when.

## 1. Invite + leave DTOs + routes

Api layer only. Handlers may 501. No generate. No SQL.

Email on send: `[EmailAddress]` plus `[RegularExpression(Email.Pattern)]`. Names: required, trimmed, `PersonFieldRules` length. `DateTimeOffset` on invite timestamps. Accept is **not** the same subject as GET — the invitee is a different account. They must be signed in; they must **not** be required to confirm a phone first (closed decision above; wired in §5). Leave is `RequireAuth` + `RequirePhoneConfirmed` like GET.

**Add**

- `apps/api/src/FinoboPlatform.Api/Modules/Household/Requests/CreateInviteRequest.cs` — required `email`, `first_name`, `last_name`. Not `invited_person_id`. Not job / dates / economy.
- `apps/api/src/FinoboPlatform.Api/Modules/Household/Requests/AcceptInviteRequest.cs` — body carries the raw token
- `apps/api/src/FinoboPlatform.Api/Modules/Household/Responses/InviteResponse.cs` — `email`, `expires_at`, `created_at`. No token.
- `IInvite<TDraft>` + `HouseholdInvite` — HouseholdService implements both ports

**Edit**

- `GetHouseholdResponse.cs` / `HouseholdSnapshot` — `invite` (`InviteResponse` / snapshot or `null`)
- `HouseholdRoutes.cs` — `/invite`, `/invite/accept`, `/leave` and operation ids `createHouseholdInvite`, `revokeHouseholdInvite`, `acceptHouseholdInvite`, `leaveHousehold`
- `HouseholdEndpoints.cs` — `MapPost` / `MapDelete` invite, `MapPost` accept, `MapPost` leave — all **204** (no household body)

Do **not** add `/invite/decline`.

**Stop when:** the four operations are mapped.

## 2. SQL: household_invite

**Add** `apps/api/tools/FinoboPlatform.Migrator/Sql/Schema/<timestamp>_household_invite.sql` — `platform.household_invite`:

There is **no** `email` column. The invited address lives on `platform.person`. The invite points at that row.


| Column                 | Shape                                                                                                      |
| ---------------------- | ---------------------------------------------------------------------------------------------------------- |
| `id`                   | `uuid` PK                                                                                                  |
| `household_id`         | FK `household` not null, on delete cascade                                                                 |
| `invited_by_person_id` | FK `person` not null                                                                                       |
| `invited_person_id`    | FK `person` not null                                                                                       |
| `token_hash`           | `text` not null unique — SHA-256 hex (`^[0-9a-f]{64}$`, `ServiceTokenSecret.Hash`). Plaintext never stored |
| `expires_at`           | `timestamptz` not null                                                                                     |
| `accepted_at`          | `timestamptz` null                                                                                         |
| `revoked_at`           | `timestamptz` null                                                                                         |
| `created_at`           | `timestamptz` not null default now()                                                                       |


`expires_at` is written by the API (`now() + InviteTtl`). Do not default it in SQL.

CHECKs (single-row): `token_hash ~ '^[0-9a-f]{64}$'`; `invited_by_person_id <> invited_person_id`; `accepted_at is null or revoked_at is null`; `expires_at >= created_at`. Mint with `ServiceTokenSecret.Generate` / `Hash` — do **not** insert into `platform.service_token`.

Do **not** add a unique index on live `(household_id)`. One live invite is a write rule (subtask 3).

**Concurrency — copy** `HouseholdRepository.CreateAsync` **and** `LinkAsync`**.** Every invite/leave write takes `select … from platform.household where id = … for update` on the household it mutates, in the same transaction as the write. Caps and partner-replace (kick vs reuse) are checked **after** that lock. Max two adult **rows** after send when send inserts a placeholder. `token_hash` unique stops a replay of a stored hash.

Accept locks **two** households when the invitee has one: take both `household` rows `for update` in **id order** (smaller uuid first) so accept-vs-accept or accept-vs-leave cannot deadlock. Also `for update` the invite row before the membership write; a second accept of the same token then waits and sees `accepted_at` set → 4xx. Lock the invitee's `person` row `for update` before clearing/deleting their old household (same reason as signup). Accept does not set `auth_user_id`.

Leave: lock the household, count adults with `auth_user_id is not null`, refuse if the caller is the last. Two concurrent leaves of the last two logged-in adults serialize on the household row — the second sees one remaining and may succeed; the last one still fails.

Writes stay `service_role` only. No column-level UPDATE on household-link columns. `token_hash` is not granted to `authenticated`.

RLS `select` when `household_id = current_household_id()`; `grant select` to `authenticated`; **no write policies**. **Do not grant** `token_hash` **to** `authenticated` — column-level revoke. The hash is not on the GET DTO either.

Extend the mermaid in `apps/api/docs/modules/household.md`:

```
household ||--o| household_invite
person ||--o{ household_invite : invited_by
person ||--o{ household_invite : invited
```

**Edit after migrate** (do not hand-edit entities)

- Re-scaffold `PlatformDbContext` + `Entities/`. Expect a `HouseholdInvite` entity.

**Edit**

- `PolicyMatrix.cs` — `household_invite: select household`

**Stop when:** `pnpm dev:reset` applies clean; the mermaid matches the table; `authenticated` cannot `select token_hash`.

## 3. POST and DELETE /household/invite

Send and revoke. Token is generated in the API, hashed, stored. GET then returns `InviteResponse` for the live row, or `null`.

Invite uses the **partner** slot — the other adult, not the caller (`is_self = false`). Never a third adult row in **this** household on send.

**Resolve** `invited_person_id` **(every POST, including resend)**

Look up `person` by `lower(email)` first. That is how the invite row gets a `person_id`. Do it in the same transaction as the insert, not as a public “does this email exist?” endpoint.

1. Email already belongs to a person (any household, including a placeholder from an earlier invite) → **do not create a new person**. Invite that `person_id`. Names in the body are for the mail only — do not overwrite their row.
2. Email is new and there is no partner yet → insert one adult placeholder (`email`, `first_name`, `last_name`, still max 2), then invite that row. Adult 2 fills job / dates / income later with `PATCH /person/{id}`.
3. Household already has two adult rows and the partner has **no** `auth_user_id` → reuse or replace that placeholder with the invited person and invite them.
4. Household already has two logged-in adults → no invite. They must leave first.

**Re-issue / invite-again.** Same route, no extra path. Revoke the live invite, keep the same `invited_person_id`, insert a new row (new token, hash, `expires_at`), mail again. Five invites to `ane@…` = one person, five invite rows, one live. Adding Adult 2 **without** an invite is still `POST /household/link` + `PATCH`.

**4xx on send**


| Case                                                                                                | Why                                          |
| --------------------------------------------------------------------------------------------------- | -------------------------------------------- |
| Invite email equals the caller's email                                                              | cannot invite yourself                       |
| Invite email equals the partner's email, when that email is not null and `auth_user_id` is not null | cannot invite the address already on Adult 2 |
| Two logged-in adults already                                                                        | partner must leave first                     |


A placeholder partner with `email` null is fine — that is the normal “send invite to this address” path. The invited person's row holds the email.

**4xx on accept** (also in subtask 5): expired (`now() >= expires_at`); already accepted (`accepted_at` set); revoked; wrong token; caller is not the invited person (`auth_user_id` does not already match).

**Add**

- Send / revoke on `HouseholdRepository` — `service_role` scope, one transaction, household row `for update` first. Send: revoke any live invite, look up email, reuse or create **one** person, insert with `expires_at = now + InviteTtl`. Two concurrent sends serialize on the household row.
- `HouseholdOptions` — `InviteTtl` (default `HouseholdFieldRules.InviteTtl`). Bind from `Household:InviteTtl`.

**Edit**

- `HouseholdRepository.cs` + `IHouseholdRepository` + `IInvite<HouseholdInvite>` + endpoints — **204**. Do **not** add `HouseholdRpc`.
- GET read — join the live invite (`accepted_at` and `revoked_at` both null) and the invited person's `email`. Never select `token_hash` into the snapshot.

**Stop when:** POST shows a live invite on GET; DELETE clears it; a second POST to the same email replaces the live invite and does **not** insert a second person. Mail can still 501 until subtask 4.

## 4. Resend — mail the landing link

Mailing is **in scope**. After the invite row is stored, the API sends one transactional email through Resend (the provider). Re-issuing the invite is still `POST /household/invite` in subtask 3 — this slice is the mailer. Keep the copy short. Do not spend time on a designed template.

Greet with the draft names. The mailed link is not accept.

The email link is **not** accept. It opens a page. That page has the Accept button.

**Link**

```
{Auth:WebAppUrl}/household/invite?token={rawToken}
```

Same `WebAppUrl` as magic-link / confirmation (`Auth__WebAppUrl`). Opening the URL only renders the page. Accept is the button's `POST /household/invite/accept`.

**API — copy the SMS port**

- `IEmail` in `Core/Email/Interfaces`. Core must not reference Resend.
- `LoggingEmail` and `UnconfiguredEmail` stay internal in Infrastructure. `EmailFactory.TryAddStandIn` registers the stand-in when the API key or the from address is missing: log in Development and Test, refuse otherwise. Same split as `ISmsClient`.
- `ResendEmailClient` lives in `Api/Email`, not Infrastructure. The Resend SDK depends on `Microsoft.AspNetCore.WebUtilities`, which Infrastructure must not reference (FINOBO001). `PlatformEmailStartup` registers it when the factory returns false. Look up the current stable `Resend` NuGet version at add time (`Directory.Packages.props`).
- Config: `Resend:ApiKey` (`Resend__ApiKey` / existing `RESEND_API_KEY`), `Resend:From`. Local From matches GoTrue's SMTP sender: `development@beta.finobo.dk` (already on a verified Resend domain). Do not use `onboarding@resend.dev`.
- Idempotency key per send: `household-invite/{inviteId}` so a retry does not double-mail.
- Tests: capturing double. Never dial Resend from Test. Contract test: send calls the mailer with the landing URL; the raw token is in the URL and not in the HTTP response.

**Body (working, not pretty)**

Subject: `You have been invited to a Finobo household`

HTML, as plain as `supabase/templates/confirmation.html`: heading, one sentence, one link to the landing URL above. The link text is “Open invite”, not “Accept”. Danish + English is fine if one language is faster — pick one and ship.

**Web landing (this story — otherwise the mail goes nowhere)**

- TanStack Start route `/household/invite` with search param `token`.
- If the visitor is not signed in, branch on the invited person (from the token), then return here with the token still in the query:
  - login already exists (`auth_user_id` set) → `/login?redirect=…`
  - no login yet → `/signup?redirect=…` (carry `invite_token` into create-account when that path is used)
- Do **not** send every anonymous visitor to login. The current `verifyAuthenticatedSessionOrReturnTo` → `/login` is the bug this bullet replaces.
- Signed-in: show a single **Accept** button. Click → `POST /household/invite/accept` `{ token }`. Success → household. 4xx → the invite is gone / expired / already used.
- Do not accept on page load.

**Stop when:** a local send with `RESEND_API_KEY` set delivers a mail whose link opens the landing page; an invitee with no login is sent to signup (not login); an invitee who already has a login is sent to sign in; after either path the page shows Accept; GET still never returns the token.

## 5. POST /household/invite/accept

Accept is one transaction on `HouseholdRepository`. Lock order is in subtask 2 (households by id, then invite row, then invitee's person).

On accept:

1. The invited person (`invited_person_id`) is unlinked from their old household and linked to the inviter household.
2. The caller's `auth_user_id` must already equal that person's. Signup attach or an earlier login sets it. Accept refuses a mismatch and does not set `auth_user_id`.
3. Old household: never merge. Delete it unless another adult **with a login** remains (placeholder partner + children go with it); otherwise the invitee leaves and the old household stays.

Do **not** copy fields onto a placeholder Adult 2 and then delete the invitee. The invited person **is** the member. Signup-with-token (below) exists so we do not end up with two person rows for one auth user.

Acceptance matches `invited_person_id`. `expires_at` is on the row (lifetime = `InviteTtl`). Cancelled (`revoked_at`), expired, wrong token, or already accepted → 4xx. One accept only. Caller must be the invited person, or the signup path below must already have attached them.

**Phone is not a gate on accept.** Lift `POST /household/invite/accept` off the household group's `.RequirePhoneConfirmed()` — `RequireAuth` only, same split as the unguarded landing GET. Send / revoke / leave stay on the group. The loan calculator and onboarding OTP keep `PhoneVerifiedProof`; do not weaken those.

`GET /auth/me` currently requires a confirmed phone, and `verifySession` treats that 403 as “go to onboarding”. Accept's server fn must not take that path: a signup invitee has a session and no `phone_confirmed_at`. Either stop using `me` as the session probe on this route, or give `verifySession` a return-to that does not dump them into the calculator. After a 204 they may still hit phone on GET household / dashboard — that is out of this slice unless we decide they can use the rest of the app without a phone.

**Signup with a live invite.** The placeholder has **no** `auth.users` row, so first signup is not “email already taken”. `handle_new_user` tries to insert a `platform.person`, and `on conflict do nothing` skips that insert on `auth_user_id` or on `person_email_unique_idx`. The common case is the email index: the placeholder already holds the address, so the trigger inserts nothing.

We cannot put the new person row into the inviter household at create-account. Join is accept.

- Create-account with a valid live `invite_token` → **skip** `CreateHousehold`. Attach the new `auth_user_id` to `invited_person_id`. Where the trigger inserted a separate person, drop that row first. Where `on conflict do nothing` inserted nothing, there is no row to drop. Invalid token → 4xx (do not create a household and pretend).
- Create-account **without** a token, and the address is not already on a person → `CreateHousehold` as today, on the trigger person. Accept later refuses: that `auth_user_id` is not on `invited_person_id`. Prefer carrying the token from the landing page into signup so this branch is unused.
- Create-account **without** a token, when the address is already on a person (the placeholder, any case) → 400. `person_email_unique_idx` makes `handle_new_user` insert nothing, so there is no trigger person to put a household on. A blank token is a 400 before the account is created.
- Invitee **already has** a login → they sign **in**, not up. Accept moves their `household_id`.

Optional `invite_token` on `CreateAccountRequest` (this story). 251/252 still own `adults` / `children` on the same DTO.

**Person email unique — with the trigger change, not in subtask 2.** Send has already stored `ane@…` on the placeholder. First signup is not GoTrue `email_exists` (no `auth.users` yet). `handle_new_user` uses `on conflict do nothing`, so the email index skips the insert instead of failing the account. Attach then puts the new `auth_user_id` on the placeholder.

Do it in this order, in this slice:

1. Signup-with-token attaches (above). Where the trigger inserted a separate person, drop it. Where the email index made the trigger insert nothing, attach onto the placeholder directly.
2. New migration — do **not** edit `20260916120000_household_invite.sql`: `create unique index … on platform.person (lower(email)) where email is not null`.
3. Map a unique violation on PATCH / link / send (setting a filled email already in use) to 4xx. Null on many placeholders stays allowed. Send looks the address up with `lower(email)` first, and when the match is someone outside the household it removes the local adult placeholder (no login) so accept is not left at the adult cap.

`lower(email)` so `Ane@` and `ane@` are the same person. After the index exists, send lookup can only hit one row.

**Add**

- Accept on `HouseholdRepository` — `service_role` only, one transaction
- Unique index on `platform.person (lower(email)) where email is not null`
- Integration tests for both old-household branches under `Modules/Household/`
- Integration: signup-with-token then unique — one `person` for that email; a second insert with the same address fails

**Edit**

- `HouseholdRepository.cs` + `IHouseholdRepository` + `IInvite<HouseholdInvite>` + endpoints — **204**. Do **not** add `HouseholdRpc`.
- `[CreateAccountRequest.cs](../../apps/api/src/FinoboPlatform.Api/Modules/Onboarding/Requests/CreateAccountRequest.cs)` — optional `invite_token`
- `[create-account.ts](../../packages/api-contracts/src/onboarding/create-account.ts)` — same field
- `OnboardingService.RegisterAsync` — if token present and valid, skip `CreateHousehold` and attach to `invited_person_id`; if token present and invalid, 4xx; if omitted, `CreateHousehold` as today
- Onboarding tests — token skip creates no household; omitted token still provisions one
- Guard pin — `acceptHouseholdInvite -> Authenticated` (no `PhoneConfirmed`). Contract + a signup-without-phone accept that is 204, not 403

**Stop when:** those tests pass; Adult 2 is the invited person (including economy); the invitee has no leftover household of their own when they were the only logged-in adult there; the landing button's POST is 204 then GET shows them in the inviter household; a signup invitee with no `phone_confirmed_at` can accept; two people cannot share a filled email.

## 6. POST /household/leave + tests, Bruno

Leave returns **204** after the caller was unlinked. Only the caller, only when they have a login. Clears the three household-link columns (`household_id`, `is_child`, `is_part_time`). Last adult with `auth_user_id` cannot leave. If no adult with `auth_user_id` remains after a successful leave, delete the household (placeholder partner + children go with it) — same rule as accept's old-household half. A later `GET /household` as the leaver is not that household.

This is the route a logged-in adult uses. Unlink of a logged-in adult (251) stays 4xx.

**Add**

- Leave on `HouseholdRepository` — `service_role` only
- `apps/api/bruno/Household/Create invite.bru`
- `apps/api/bruno/Household/Revoke invite.bru`
- `apps/api/bruno/Household/Accept invite.bru`
- `apps/api/bruno/Household/Leave household.bru`
- Extra facts on `HouseholdEndpointTests.cs` — 401, 403, leave 204 then GET as the leaver is 404 / empty household, 4xx on last logged-in leave, 4xx invite own email, 4xx invite partner's existing email, 4xx accept expired, 4xx second accept, send 204 and GET shows `invite`
- Integration: two sequential accepts of the same token → first 204, second 4xx (the unique/lock path; a true parallel race is optional if the host can open two connections)

**Edit**

- Port / repository / service / endpoints
- `apps/api/docs/modules/household.md` — GET `invite` is live; mermaid includes `household_invite`

**Stop when:** leave as Adult 2 returns 204; GET afterwards as the leaver is not that household; GET as the remaining adult shows one adult; gates green; PR ready for review.

- Update the household UML in `apps/api/docs/modules/household.md` with `household_invite`. It hangs off `household` and points at two `person` rows (`invited_by`, `invited`). It is **not** a membership junction — that stays `person.household_id`.

