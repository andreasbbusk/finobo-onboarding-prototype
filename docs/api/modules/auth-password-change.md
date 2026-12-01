# auth: password change

`PATCH /auth/password` takes `password` and `confirm` and no current password, which keeps the
experience as it is (D128). Changing the password signs out every other device (D138), and the
revoke also kills the caller's own token, so the route answers 200 with a fresh session rather
than 204 (D147). `PasswordRotation` in `Core/Modules/Auth/` holds the sequence. The endpoint map
is in [`auth.md`](auth.md).

```mermaid
sequenceDiagram
    autonumber
    participant W as apps/web
    participant A as apps/api
    participant D as Postgres
    participant G as Microsoft Graph
    participant T as Entra External ID
    W->>A: PATCH /auth/password (password, confirm)
    A->>D: read the caller's address from the person row
    A->>G: revokeSignInSessions
    A->>G: write the new password
    A->>D: raise the revocation floor
    A->>T: sign in with the new password
    A-->>W: 200 user and session
```

The order matters at three points:

- **The address is read before anything is written**, so an account this cannot finish for is
  refused while the old password still works. It comes from the person row, not the token's
  `preferred_username`, because an email change leaves an older token with a stale username
  (D149).
- **The revoke comes before the password write.** A password write revokes nothing at Entra, so
  without the revoke D138 goes unmet. Write-then-revoke makes the tenant refuse the new password
  for up to about five minutes, so step 6 could not hand back a session. The tenant behaviour
  behind this is in [`entra.md`](../shared/entra.md).
- **The floor is raised before the sign-in.** Raised after it, the floor would refuse the new
  session too.

`PasswordRotationTests` pins the sequence as an ordered list of calls.

| What failed | Answer | What is left |
| --- | --- | --- |
| the body breaks the tenant's password rule | 400, `Request validation failed` | nothing written or revoked |
| no person row, or no address on it | 404, `No email on account to sign in with` | nothing written |
| the revoke | 500, `Failed to update password` | nothing changed |
| Graph refused the password | 401, `Sign in again with your current password - it was not changed` | sessions gone, old password works |
| the floor write | 500, `Failed to revoke the account's sessions` | new password set, no session |
| the sign-in | 401, `Password updated - sign in again` | new password set, no session |

## The two 401s

The two 401s mean opposite things about the password, and both carry `unauthorized`. The
envelope's `details` tells them apart:

```json
{ "error": { "code": "unauthorized", "message": "…", "details": { "passwordChanged": false } } }
```

`false` means sign in with the old password, `true` with the new one. The contract publishes the
shape as `updatePasswordFailureDetailsSchema`. `apps/web` reads it in `changePassword`
(`features/auth/auth.password.ts`): it clears the session cookies on either 401, because both
end every session, and then picks the message. A 401 whose `details` does not parse falls back
to `auth_error_session_expired`, which claims nothing about the password. The password reset
answers the same two 401s with the same `details`.

## Worth knowing

- An outage or a rate limit on any of the three provider calls escalates to 502 or 429 first,
  so a caller can see a 502 for a password that did change.
- The revoke's 500 is the only failure the caller can retry with the credential it already
  holds, which is why it is the one answer that says nothing changed.
- `password === confirm` cannot be expressed in OpenAPI. `UpdatePasswordRequest.Validate` checks
  it and answers the usual 400 with `passwords_do_not_match` against `confirm`, and the client
  half is an overlay in `packages/api-contracts/overlays/`.
- The route has no rate limit. Nobody asked for one, and a per-IP limit on a route behind a
  session would be a behaviour change of its own.
