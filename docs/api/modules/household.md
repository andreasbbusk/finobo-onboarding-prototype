# household

Who belongs to whom, and the fields `GET /household` needs to answer. Membership
is a foreign key on `platform.person`, not a junction table.

```mermaid
erDiagram
    household ||--o{ person : "household_id"
    person ||--o{ economy : "person_id"
    household ||--o| household_invite : "household_id"
    person ||--o{ household_invite : invited_by
    person ||--o{ household_invite : invited

    household {
        uuid id PK
        timestamptz created_at
    }

    person {
        uuid id PK
        uuid household_id FK
        boolean is_child
        boolean is_part_time
        date date_of_birth
        text job_title
        date hired_on
    }

    economy {
        uuid id PK
        uuid person_id FK
        timestamptz created_at
        numeric gross_income_monthly
        numeric net_income_monthly
    }

    household_invite {
        uuid id PK
        uuid household_id FK
        uuid invited_by_person_id FK
        uuid invited_person_id FK
        text token_hash
        timestamptz expires_at
        timestamptz accepted_at
        timestamptz revoked_at
        timestamptz created_at
        timestamptz mailed_at
    }
```

A household is nothing but its `id`, and `person.household_id` is the only place
that says who is in it. `household_invite` is not a second membership junction:
who belongs to a household is still decided by `person.household_id` alone, and
the invite table only tracks one invite's lifecycle — at most one live row
(`mailed_at` set, `accepted_at` and `revoked_at` both null, not expired) per household, enforced as a write
rule rather than a schema constraint. CHECKs still refuse a row that is both
accepted and revoked, an invite to the sender, an expiry before `created_at`,
and a `token_hash` that is not 64 lower-case hex characters (the stored form
of `ServiceTokenSecret.Hash`). There is no `email` column on the invite;
the invited address lives on the `person` row `invited_person_id` points at.
`token_hash` is the SHA-256 hex of a token minted and mailed by the API — the
plaintext is never stored, and the column carries no grant to `authenticated`
at all, so a client reading its own household's invite over PostgREST or a
direct query sees every other column and a `42501` on that one.

An adult cannot become a child — the write is refused and the row stays an
adult, income included. `is_child` is the household role,
not age: a child over 18 stays in `children[]` and never gets an economy row.
GET projects `is_child` into `adults[]` or `children[]`. `is_part_time` is a
child-only attribute that a check constraint refuses on any row where
`is_child` is false. The reverse holds for employment: `job_title` and `hired_on`
are adult-only, refused with a 400 on link and on `PATCH /person/{id}`
(`HouseholdMessages.EmploymentNotValidForChild`). Those are the only two writes
that set either column, and the link write also drops both for a child. Every RLS
policy here composes with `platform.current_household_id()`, a `SECURITY DEFINER`
lookup of the caller's own `household_id` **when they are an adult**. A signed-in
child keeps `person: select own` (their own row) but the helper returns null, so
they cannot read the household row or the other members — parents' identity,
income and loans stay off that path.

`GET /household` reads as the signed-in caller under those policies. A caller who has a
person row and no household is provisioned one here, one adult and no children, and the read
answers that household. A caller with no person row is not found. Adults and
children are the same person shape on the wire; `is_child` only chooses which
array a row lands in. Age, `is_eighteen_or_above` and seniority are derived in
Core from `date_of_birth` / `hired_on`; they are not columns. Income sits on the
person as nested `economy`, or null when they have none. Children never have a
row. Nested `economy` is the current pair only — the same pair is
`GET /person/{id}/economy`. `GET /person/{id}/economy/history` returns
`gross_income_history` and `net_income_history` — every recorded figure, oldest
first; the last element is current. A graph reads that history route, not GET
household.

## Provisioning

`HouseholdRepository.CreateAsync` is the provisioning write. It runs in a
`service_role` scope rather than as an RLS-guarded path: idempotent (a person
who already has a `household_id` gets that id back — that read takes `FOR UPDATE`
on the person row so two concurrent calls cannot both insert), clamped to the
`HouseholdFieldRules` caps of 1-2 adults and 0-10 children rather than refused, and it does not call
`platform.assert_onboarding_person_writable` — provisioning is not an
onboarding-field write gated by phone confirmation, so a confirmed adult can still
provision a household later. `OnboardingService.CreateAccountAsync` calls
`HouseholdService.CreateHouseholdAsync` with the request's optional `household` counts
(omitted, 1 and 0) after the case is persisted and before the confirmation email; each
member beyond the caller is an empty placeholder row. `create-account` already answers 400
to a count outside the caps, so the clamp is only a backstop.
`POST /onboarding/calculate` makes the same call for the anonymous person it stores its case on, with
the request's required `household` counts and its optional bank, fixed expenses and salaries. The insert puts
the bank on the caller and the adult placeholder, never a child, the expenses on the household, and each
salary as a `platform.economy` row on the caller or the adult placeholder; a
caller given no bank keeps any bank already on its row, and a household that already exists is returned
unchanged. The unclaimed case purge deletes that household and its
placeholders with the case ([onboarding](onboarding.md#what-a-failure-leaves-behind)).
`GET /household` makes the same call with 1 and 0 when the caller has a person row and no
household, then reads that household back. Phone confirmation is
`confirm-account`, which stamps `phone_confirmed_at` later, so a failed confirm
leaves the person and that household (D143). A household failure still happens
before the mail. Signup without an invite token therefore leaves exactly one
household, holding the caller and the placeholders the counts asked for. Signup with a
live invite token skips `CreateHouseholdAsync` and ignores the counts;
that path is under Invite accept. Members added later come through
`POST /household/link` (`HouseholdRepository.LinkAsync`): it locks the household
row `FOR UPDATE` and refuses past the same two caps with a 409. Income figures
in the body, including `0`, write one `platform.economy` row in that same
transaction. A link without figures writes none. There is no `adult_count` / `children_count`
on `household` — the only record of how many people live there is
`adults[].length` / `children[].length` on `GET /household`.

## Membership: unlink

`POST /household/unlink` (`HouseholdRepository.UnlinkAsync`) takes the same
household `FOR UPDATE` lock as link, then deletes a `platform.person` row — a
placeholder adult or a child, never a count. A member with their own login
answers 400: removing *them* is leaving, a separate route (PLAT-400). An unknown
id, or one belonging to another household, is a 404.

Income disappears with the person: the `person_drop_economy_on_delete` trigger
wipes that member's `platform.economy` rows in the same statement, so the
repository issues one delete.

Membership is not identity. Link and unlink change who is *in* the household;
changing a member's name, employment or income is `PATCH /person/{id}`
(`HouseholdService.PatchPersonAsync`, see [`person`](person.md)), which never adds or
removes a row.

## Invite send

`POST /household/invite` takes only `email` and `first_name`; it never asks for the invitee's
last name, which they type at signup. It mails any address the caller names, so it carries the
`householdInviteSend` [rate limit](../shared/rate-limiting.md#the-policies).

The mail is `Core/Email/Templates/household-invite.html`, in Danish, rendered by
`EmailTemplate`. The subject names the inviter by their stored first name and
never uses a last name. Control characters are dropped before the name reaches
the template. The body
carries the invitee's first name and the landing link (`Auth:WebAppUrl` +
`?token=`). **The caller chooses the invitee's first name and the recipient**,
so a name must only ever reach the mail through a template placeholder, which
HTML-encodes it — interpolating it into HTML would let anyone send a
Finobo-branded mail with their own markup to any address.
`HouseholdServiceTests` pins that. Each send presents `household-invite/{inviteId}`
as the idempotency key.

A send is two short transactions with the mail between them. The first saves the
new row with `mailed_at` null, which no live lookup sees, and leaves the live
invite alone. The mail goes out with no transaction open. When it is delivered,
the second locks the household again, revokes the live invite and stamps
`mailed_at` on the new row. A refused mail is a `500 internal_error`
(`SendInviteMailFailed`) that deletes the new row, so the previous invite stays
live. If the second transaction fails after a delivered mail, the new row stays,
unmailed and never live, and the previous invite is still the one `GET /household`
shows.

## Invite landing lookup

`GET /household/invite?token=` is unguarded. The mailed link lands there before the
invitee has a session, so the token — hashed and looked up against `token_hash` —
is what identifies them, not a typed email. The body is only `has_login`: true
sends the web app to sign in, false to signup. Expired, revoked, accepted, unmailed and
unknown tokens are the same 404, so the lookup is not an oracle. `authenticated`
has no grant on `token_hash`; the read runs as `service_role`.

## Signup from the invite link

`POST /auth/signup/invite` signs an invitee with no login up onto the invited person; the auth module
owns the flow ([registration](auth-registration.md)). This module supplies the read:
`HouseholdRepository` implements `IInviteeRepository.FindLiveInviteeAsync` with the landing lookup's
query, while `InviteLanding` stays address-free, so the public `GET /household/invite` is no address
oracle. Accept then finds `auth_user_id` already equal to the caller and answers 204.

## Invite accept

`POST /household/invite/accept` (`HouseholdRepository.AcceptInviteAsync`) is
`RequireAuth` only — not on the `household` group's `.RequirePhoneConfirmed()`.
A signup invitee reached through the mailed link may have no confirmed phone at
all, and accept must not be gated on one the way GET, link, unlink, send, revoke
and leave are.

**Lock order**, so accept-vs-accept and accept-vs-leave cannot deadlock: both
households `FOR UPDATE` in id order (smaller first — one lock where the invitee
has none yet or already sits in the inviter's household), then the invite row,
then the invitee's person row. 4xx (`BadRequestException`) for an unknown
token, an expired, revoked or already-accepted invite, and a caller who is not
the invited person (`invited_person_id.auth_user_id` must already equal the
caller — set either by an earlier login or by a signup with the invite token
below).

On success: `invited_person_id.household_id` moves to the inviter's household
(a no-op when send already put the placeholder there directly — the common
case for a first invite with no partner yet), and the invitee's **old**
household — when it differs from the inviter's — is deleted unless another
adult with a login remains there, placeholder partner and children going
with it. Accept does not set `auth_user_id`. Never a merge: the invited
person *is* the member, not copied onto a placeholder Adult 2.

**Signup with a live invite token.** The token rides on
`CreateAccountRequest.inviteToken`. At `create-account`,
`HouseholdService.FindSignupInvitedPersonAsync` resolves it to the invited person — a live invite
whose person has no login — and the case is written onto that person at once; the
registration is opened for them too. No second person row and no household are created:
the invited person already has one, and joining the inviter's is `AcceptInviteAsync`'s job.
A blank or dead token is a 400 there, before any account exists. The address in the
request may differ from the invited one; if it is on some other row, the no-token rules
below apply to it.

`confirm-account` is then the ordinary path, since the flow row already names the
invited person: the registration links the account onto it and onboarding is completed there.
Nothing is held in process, so a restart between the two requests loses nothing. One
check is added: if an invite named the person and none is live any more —
revoked or expired since `create-account` — the confirm is a 400
(`OnboardingMessages.InviteTokenInvalid`) and the account is rolled back, leaving the case
on the placeholder with `auth_user_id` cleared (D143). An abandoned invite signup likewise
leaves its case on the placeholder.

**`person_email_unique_idx`** — `unique index … on platform.person
(lower(email)) where email is not null` — is why signup writes onto the
invited person rather than beside them: one address, one person row. Send looks the address up with
`lower(email)`, the same comparison the index uses, so `Ane@` and `ane@` are
one person. When that person already lives in another household and this
household still has an adult placeholder with no login, send removes the
placeholder in the same transaction. Accept can then move the real person in.
Leaving the placeholder would make accept count two adults plus the incoming
one and answer 409.

`HouseholdRepository` maps a violation of the index on `POST /household/link`,
`PATCH /person/{id}` and `POST /household/invite` to a 400
(`HouseholdMessages.EmailAlreadyInUse`). `save_contact_with_consents` does not
map it, and a duplicate reached through it (not through an invite) still
surfaces as a raw 500.

Signup **without** a token looks the address up before it inserts. A row an
abandoned signup on the same proved number left behind is deleted and replaced (PLAT-470); a row with a login is a
409; any other row with no login — a live or dead invite placeholder, a linked
member — is a 400 (`OnboardingMessages.EmailAlreadyInUse`) and is not touched,
because taking it over would put a stranger's signup into someone else's
household. The table is in
[`onboarding.md`](onboarding.md#what-a-failure-leaves-behind).

## Leave

`POST /household/leave` (`HouseholdRepository.LeaveAsync`) unlinks the caller
from their own household — the route a logged-in adult uses; `POST
/household/unlink` still refuses a target with their own login, since removing
*them* is leaving, not unlinking. Same guard pair as GET, link, unlink, send
and revoke (`RequireAuth` + `RequirePhoneConfirmed`) — accept is the one
exception.

Same household `FOR UPDATE` lock as link and unlink. The caller is read again
after that lock, so a move that committed before it is not cleared. The write
counts adults with an `auth_user_id`; the last one is refused with a 400
(`HouseholdMessages.LastAdultWithLoginCannotLeave`) before anything is
cleared, so two concurrent leaves of the last two logged-in adults serialize
on that lock — the second sees one remaining and may succeed, the last one
still fails. On success, `household_id`, `is_child` and `is_part_time` are
cleared on the caller.
