# auth: password reset

`POST /auth/forgot-password` opens a reset and `POST /auth/forgot-password/confirm` closes it,
with the tenant's eight-digit code in between. The confirm is a password change as well, so it
revokes every session and answers 200 with a fresh one, like
[`PATCH /auth/password`](auth-password-change.md). `PasswordReset` in `Core/Modules/Auth/` holds
both steps. The endpoint map is in [`auth.md`](auth.md).

## The start answers the same for every address

The start answers **202 with a flow id** whether or not the address has an account, so it cannot be
used to test an address. For an address that exactly one person row with an account carries, it
calls `resetpassword/start` and `challenge`, which makes the tenant hand the code to the Entra mail
router to mail ([`email.md`](../shared/email.md#the-entra-mail-router)), and writes a
`password_reset` flow. For any other address it writes nothing and answers an id that opens no flow;
the confirm then gives that id the same 400 as a wrong code. It also swallows every refusal from the
tenant, not only `user_not_found`, because an answer that varied with the refusal would still say
the tenant knows the address. An outage or a rate limit still escalates.

What is left is a timing difference. An unknown address makes one database read and no tenant
call, against two tenant calls and a flow write for a known one. Calling the tenant for every
address would close the gap and spend the tenant's rate limit on addresses with no account;
flooring the response time would close it without that cost. Neither is built.

## The confirm

```mermaid
sequenceDiagram
    autonumber
    participant W as apps/web
    participant A as apps/api
    participant D as Postgres
    participant T as Entra External ID
    participant G as Microsoft Graph
    W->>A: POST /auth/forgot-password/confirm (flowId, code, password, confirm)
    A->>D: charge one attempt on the password_reset flow
    A->>D: check the address still names the flow's person
    A->>T: resetpassword/continue with the code
    A->>D: spend the flow
    A->>G: revokeSignInSessions
    A->>T: resetpassword/submit, then poll until succeeded
    A->>D: raise the revocation floor
    A->>T: sign in with the new password
    A-->>W: 200 user and session
```

The contract checks the new password against the tenant's rule before step 2, so the common
refusal is a 400 with nothing charged (D155). After that, the order matters:

- **The address is checked again (step 3)** so the revoke and the floor land on the account the
  tenant is writing to. An address that has moved since the code was mailed is refused.
- **The flow is spent right after the code (step 5).** A retry would present the pre-code
  handle, and whether the tenant accepts it after a successful `continue` is unmeasured. So
  every later failure is final, and the customer starts a new reset.
- **The revoke sits after the code and before the password (step 6).** Before the code, anyone
  who knows an address could sign every device out. After the password, the tenant refuses the
  new password for up to about five minutes (D156).
- **The poll waits at most 15 seconds.** Only `succeeded` counts. `failed` is a refused
  password, and a poll still running when the window closes escalates as no answer, a 502,
  because whether the password changed is unknown.

| What failed | Answer | Password at the tenant | What the customer does |
| --- | --- | --- | --- |
| a wrong code, an expired, spent, unknown or other-kind flow, or a moved address | 400, `Invalid or expired code` | unchanged | retries the code, or starts over |
| the flow could not be spent | 500, `Failed to record the password reset` | unchanged | starts a new reset |
| the revoke | 500, `Failed to update password` | unchanged, sessions intact | starts a new reset |
| the tenant refused the password, or the poll reported `failed` | 401, `Sign in again with your current password - it was not changed` | unchanged, sessions gone | starts again with another password |
| the poll did not finish | 502 | unknown | tries the new password, then the old one |
| the floor write | 500, `Failed to revoke the account's sessions` | changed | signs in with the new password |
| the sign-in | 401, `Password updated - sign in again` | changed | signs in with the new password |

The two 401s carry the same `details.passwordChanged` as the password change's, and the web
reads them with the same helper ([the two 401s](auth-password-change.md#the-two-401s)).

## Worth knowing

- `apps/web` holds the flow id in the httpOnly `finobo_pr` cookie, so a party that did not run
  the start cannot spend the flow's attempts. Confirming by address and code was rejected for
  that reason: it would make the flow's credential something anyone who knows the address holds.
- An address that two person rows with an account share opens no reset, because the reset could
  land on the wrong account.
- Only a wrong code keeps its attempt charge. An outage, a 429 or a moved address is refunded.
- The tenant's banned-password list is not published, so the contract cannot catch every
  password it refuses. Such a password costs the customer their sessions and leaves the password
  unchanged, the trade D155 accepted.
