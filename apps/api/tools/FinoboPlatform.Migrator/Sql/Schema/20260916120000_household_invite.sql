-- PLAT-424: platform.household_invite — the table, RLS and grants only.
--
-- One row per invite. The address lives on platform.person, not an email
-- column. expires_at is written by the API (now() + HouseholdFieldRules.InviteTtl);
-- this migration does not default it. household_id and invited_person_id
-- cascade; invited_by_person_id does not, because a logged-in adult leaves
-- before they can be removed. One live invite per household is a write rule
-- under FOR UPDATE, not a unique index. Writes are service_role only.
-- Reads use current_household_id(). Membership stays on person.household_id.

-- =============================================================================
-- platform.household_invite
-- =============================================================================

create table platform.household_invite (
  id uuid primary key default gen_random_uuid(),
  household_id uuid not null references platform.household (id) on delete cascade,
  invited_by_person_id uuid not null references platform.person (id),
  invited_person_id uuid not null references platform.person (id) on delete cascade,
  token_hash text not null unique,
  expires_at timestamptz not null,
  accepted_at timestamptz,
  revoked_at timestamptz,
  created_at timestamptz not null default now(),
  constraint household_invite_token_hash_sha256_chk
    check (token_hash ~ '^[0-9a-f]{64}$'),
  constraint household_invite_not_self_chk
    check (invited_by_person_id <> invited_person_id),
  constraint household_invite_not_accepted_and_revoked_chk
    check (accepted_at is null or revoked_at is null),
  constraint household_invite_expires_not_before_created_chk
    check (expires_at >= created_at)
);

comment on table platform.household_invite is
  'One row per invite. The address lives on platform.person via invited_person_id. expires_at is set by the API (now() + HouseholdFieldRules.InviteTtl), with no SQL default. Membership stays on platform.person.household_id.';
comment on column platform.household_invite.invited_by_person_id is
  'The adult who sent the invite. No ON DELETE CASCADE: they leave the household before they can be removed.';
comment on column platform.household_invite.invited_person_id is
  'The person being invited. Deleting that person deletes their live invite.';
comment on column platform.household_invite.token_hash is
  'SHA-256 hex of the mailed token (ServiceTokenSecret.Hash). Plaintext is never stored, and authenticated has no grant on this column.';
comment on column platform.household_invite.expires_at is
  'Set by the API to now() + HouseholdFieldRules.InviteTtl. No SQL default.';
comment on constraint household_invite_token_hash_sha256_chk on platform.household_invite is
  'The stored form is a SHA-256 digest: 64 lower-case hex characters. Unique alone would accept any string.';
comment on constraint household_invite_not_self_chk on platform.household_invite is
  'The invited person is not the sender. Invite-your-own-email is the same rule on the write path.';
comment on constraint household_invite_not_accepted_and_revoked_chk on platform.household_invite is
  'A row is live, accepted, or revoked — never accepted and revoked together.';
comment on constraint household_invite_expires_not_before_created_chk on platform.household_invite is
  'HouseholdFieldRules.InviteTtl is a forward interval, so expires_at cannot precede created_at.';

alter table platform.household_invite enable row level security;

-- No table-wide GRANT SELECT. A table-level ACL still permits every column,
-- so REVOKE SELECT (token_hash) on top of a table-wide grant does not hide
-- the column. Listing every column except token_hash is what withholds it.
grant select (
  id,
  household_id,
  invited_by_person_id,
  invited_person_id,
  expires_at,
  accepted_at,
  revoked_at,
  created_at
) on table platform.household_invite to authenticated;

create policy "household_invite: select household" on platform.household_invite
  for select to authenticated
  using (household_id = platform.current_household_id());

-- No write policies. Writes are service_role through HouseholdRepository,
-- same as platform.household, platform.person and platform.economy.
