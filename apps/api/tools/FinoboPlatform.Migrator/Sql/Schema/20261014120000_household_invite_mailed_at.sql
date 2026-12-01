-- PLAT-249: platform.household_invite.mailed_at — null until the invite mail is delivered.
--
-- A send saves the row unmailed, mails it outside any transaction, then sets mailed_at
-- and revokes the previous invite. Every live lookup requires mailed_at, so a row whose
-- mail failed or never finished is not live. service_role reaches the column through the
-- schema's default privileges. authenticated has no grant: none of its reads selects it.

alter table platform.household_invite
  add column mailed_at timestamptz;

-- Rows written before this script were mailed. Forced RLS hides them from finobo_owner,
-- so the update would match nothing unless the owner's exemption is lifted for it.
alter table platform.household_invite no force row level security;

update platform.household_invite
   set mailed_at = created_at
 where mailed_at is null;

alter table platform.household_invite force row level security;

comment on column platform.household_invite.mailed_at is
  'When the invite mail was delivered. Null until then, and a row with no mailed_at is never live.';
