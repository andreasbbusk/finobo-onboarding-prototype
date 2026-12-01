# auth: registration

`POST /auth/signup` opens a registration and `POST /auth/signup/confirm` closes it. In between,
the customer reads an eight-digit code. Entra builds it and hands it to the Entra mail router,
which mails it through Resend ([`email.md`](../shared/email.md#the-entra-mail-router), D185). A
code the customer has to read cannot be answered in the same request, so a registration takes two
requests (D128, D185). `POST /auth/verify-email` asks the tenant for a new code. `Registration` in
`Core/Modules/Auth/` owns all three steps. The endpoint map is in
[`auth.md`](auth.md).

```mermaid
sequenceDiagram
    autonumber
    participant W as apps/web
    participant A as apps/api
    participant D as Postgres
    participant T as Entra External ID
    participant G as Microsoft Graph
    W->>A: POST /auth/signup (email, names)
    A->>D: create platform.person, with no login
    A->>D: create a household of one adult
    A->>T: signup start, then challenge (the tenant has the router mail the code)
    A->>D: write the sign_up flow with the continuation token
    A-->>W: 202 flowId, kept in the finobo_su cookie
    W->>A: POST /auth/signup/confirm (flowId, code)
    A->>D: charge one attempt
    A->>T: continue with the code, continue with a hidden password, token
    A->>D: link the account to the person, spend the flow
    A->>G: write the names onto the account
    A-->>W: 201 user and session
```

**The person row comes first and is kept whatever the tenant says** (D141, D143). The names
and the address are a lead even if no account follows. The cost is one unclaimed person row
per refused or abandoned attempt, and the provisioner may not link by address (D143). Since
`person_email_unique_idx` (PLAT-427) made the address unique, the funnel's `create-account`
deletes that row and inserts another (PLAT-470), but this route still inserts, so a second
plain signup with the address is refused by the index. After that row exists, plain signup
creates a household of one adult and no children, through `IHouseholdService.CreateHouseholdAsync`,
the same call onboarding makes when there is no invite. A refusal of that write is tried once
more in the same request. The write is idempotent, so a first attempt that stored the household
is not duplicated. If both attempts are refused, the signup still opens and the customer still
receives the code. The failure is logged and reported. `GET /household` then provisions the
missing household, one adult and no children. Invite signup does not: the invited
person already belongs to the inviter's household.

**Signup from an invite link starts on the invited person.** Sending an invite already created
that person in the inviter's household, with the address and first name but no login, so
`POST /auth/signup` would insert a second row with the same address and
`person_email_unique_idx` would turn it into a 500. `POST /auth/signup/invite` takes
`{ inviteToken, last_name }`: the invite never carries a last name, so the invitee types it.
The last name is written in the same transaction as the flow, with the person row locked,
so a refused start changes nothing. `InviteRegistration` reads the invited person through `IInviteeRepository`
(`Core/Invites`, implemented by `HouseholdRepository` with the landing lookup's query, in a
backend scope) and does not create a household. It then opens an
`invite_sign_up` flow on that person with their own address and first name and the typed last name, through
`Registration.StartForInviteeAsync`.
No person is created. The tenant mails the code to the invited address, and the existing
`POST /auth/signup/confirm` closes the flow and links the login to that person, because the flow
already names them, but only while an invite naming that person is still live. A revoked,
expired or accepted invite answers the same 400 as a wrong code (`Invalid or expired code`) and
deletes the account the tenant may already have created. The attempt is refunded, because the
code itself was not refused. Only an `invite_sign_up` flow consults the invite table, so a plain
signup still confirms after someone invited and revoked its address. Joining the household is still
`POST /household/invite/accept`, which the web calls after confirm.

The 202 carries `masked_email`, so the invitee knows which inbox to check: the local part's
first character, one `•` per remaining character, then `@` and the domain unchanged
(`andreas@gmail.com` → `a••••••@gmail.com`). A local part of one character is masked entirely
(`a@finobo.dk` → `•@finobo.dk`). The full address is never in the response or in a
log line on this route. A dead token (unknown, expired, revoked or accepted) and an invited
person who already has a login are one 400, `Invalid or expired invite`, so the route cannot be
asked which. A person missing their address or first name gets the same 400, because the tenant
needs both, and a missing last name is refused by the request contract. An invited address the
[plus-address policy](auth.md#plus-addresses-are-refused) refuses is that policy's 400. An address the tenant already holds is still the 409 that plain signup answers.

**Three kinds of registration share one table.** A flow row in
`platform.auth_flow` has a kind, and each confirm looks up only its own:

| Kind | Opened by | Confirmed by | What confirming also does |
| --- | --- | --- | --- |
| `sign_up` | `POST /auth/signup` | `POST /auth/signup/confirm` | nothing more |
| `invite_sign_up` | `POST /auth/signup/invite` | `POST /auth/signup/confirm` | refuses unless an invite naming the person is still live |
| `onboarding_sign_up` | `POST /onboarding/create-account` | `POST /onboarding/confirm-account` | stamps `phone_confirmed_at` and `onboarding_completed_at` |

A flow finished at the wrong confirm would reach a state no later request repairs, so the other
kind's flow is not found at all. `POST /auth/verify-email` is the one step that takes any
kind: its whole input is the flow id, and a funnel customer whose code never arrives has no
other way to get a new one.

**Every refusal at the confirm is the same 400**, `Invalid or expired code`: a wrong code, an
expired, spent or unknown flow, the other kind's flow, and a person who no longer holds the
mailed address. The link repeats that check, so a resend mid-confirm is refused and the new
account is deleted. The step cannot be asked which.

**The attempt is charged before the code reaches the tenant.** The charge is one
`UPDATE … WHERE attempts < 5 AND expires_at > now`, which Postgres re-checks on the row it
locks, so guesses sent in parallel cannot all pass one read of the count. The charge is refunded
for any outcome that is not a code the tenant refused: an outage, a 429, a refusal after the
code step, or an internal error. So only a wrong code costs an attempt. A refund that fails is
logged and leaves the attempt charged.

**The customer never learns the password** (D145). This tenant asks for a password after the
code, so `HiddenPassword` draws 24 characters that meet the tenant's documented rule by
construction. A customer who wants a password of their own sets one through the password reset.

**The names reach the directory over Graph, after the last step that can roll back.** The tenant
drops sign-up attributes its user flow does not collect, so the confirm writes `givenName`,
`surname` and `displayName` from the person row. A failed name write is logged and reported to
Sentry (`NamingFailed`) and the registration still succeeds: the account works without a
display name, and rolling back would delete an account the customer has just verified.

## Worth knowing

- A failure between creating the account and spending the flow deletes the account and keeps
  the person row. The delete runs on no cancellation token, since the caller may already have
  gone.
- A refusal after the code was accepted can leave an account the platform has no id for. The
  confirm then looks the account up by address, deletes it and spends the flow.
- Every sign-up, password-reset and email-change start deletes every expired `auth_flow` row,
  of any person and any kind, since nothing else sweeps them. It also deletes the same person's
  open flow of the same kind, or an email change at either stage, so an earlier mail's code
  stops working.
- `auth_signed_up` fires when a registration is confirmed, the moment the account first
  exists.
