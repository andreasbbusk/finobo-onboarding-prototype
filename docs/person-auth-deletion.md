# Person and account deletion model

How `platform.person` relates to the account in the identity tenant, and what
happens to the person row when the account goes away.

## Separation of concerns

| Entity | Purpose |
|--------|---------|
| The tenant account | Sign-in identity (address, password, sessions), held by Microsoft Entra External ID |
| `platform.person` | Finobo domain profile (name, address, consents, linked assets), the identity state the funnel writes (`phone_confirmed_at`, `onboarding_completed_at`), and a copy of the contact details |

`platform.person.auth_user_id` holds the tenant's object id for the account. It is
nullable and carries a unique index, so a person may exist with no account attached
and an account is attached to at most one row. There is **no foreign key**: the
tenant's directory is not a table in this database.

`person.email` and `person.phone` are the copy every other module reads, and
`person.email` is what the password change signs the caller back in with — D149
makes the row authoritative rather than the token's `preferred_username`, which a
later email change leaves stale. The API keeps it current: `IPersonContactMirror`
writes the address onto the row at each point this API changes it, in a privileged
scope, because the column-level UPDATE grant to `authenticated` withholds `email`
and `phone` so a client cannot edit them. The profile UI edits the other person
fields; sign-in credentials are changed through the auth flows.

## Account removed, person retained

`IPersonProvisioner.UnlinkAsync` sets `auth_user_id` to `NULL` and leaves the
person row, its contact copy, consent history, properties and loans in place. That
supports removing sign-in access without erasing financial data, and keeps a way to
contact someone about an obligation that outlives the account.

One caller reaches it today: `Registration.DetachAsync`, the compensating path for
a registration that failed after the account was created — it detaches the row, then
deletes the tenant account. **There is no delete-my-account endpoint**; a customer
cannot trigger this. Whether a failed registration should delete the orphaned row
rather than keep it is René's open question, and `UnlinkAsync` is the one method the
answer would change.

The policies on `platform.person` are `auth_user_id = auth.uid()`, so an unlinked
row is readable and writable by nobody through the `authenticated` role.

## GDPR erasure (full data deletion)

A full erasure is a deliberate, service-level operation, not something account
deletion triggers. It removes or anonymizes person-linked data across the `platform`
schema — **including the contact copy on the person row**. Whether the tenant account
is also deleted is a separate product decision at erasure time. No tool performs it
yet: `apps/api/tools/FinoboPlatform.Tools` holds only the service-token commands.

## Schema notes

- `person.auth_user_id` is nullable and unique, with no foreign key.
- A person row is created by `IPersonProvisioner` — `ProvisionAsync` for an account
  that has none, `CreateAsync` for a registration that has not finished. Nothing in
  the database creates one.
- `authenticated` cannot insert into `platform.property`, `platform.loan` or their
  person links (`property_person`, `loan_person`), so only the backend creates and
  links them, and a customer cannot claim an unlinked asset.
