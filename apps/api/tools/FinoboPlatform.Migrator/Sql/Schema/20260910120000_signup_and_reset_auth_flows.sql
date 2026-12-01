-- Registration and the password reset hold a continuation token instead of a code digest:
-- the tenant mails the code, so this platform never sees it.

alter table platform.auth_flow
  drop constraint auth_flow_kind_chk,
  add constraint auth_flow_kind_chk check (kind in ('email_change', 'sign_up', 'password_reset'));

-- Nullable because an email change has none: its code is Finobo's.
alter table platform.auth_flow
  add column continuation_token text;

comment on column platform.auth_flow.continuation_token is
  'The identity tenant''s handle on an unfinished flow. Null where the code is Finobo''s own.';

-- The per-kind constraint below keeps the email change requiring a digest.
alter table platform.auth_flow
  alter column secret_hash drop not null;

-- A row that could never be redeemed cannot be written. `password_reset` stays unpinned
-- until something writes one.
alter table platform.auth_flow
  add constraint auth_flow_credential_by_kind_chk check (
    case kind
      when 'email_change' then secret_hash is not null and continuation_token is null
      when 'sign_up' then secret_hash is null and continuation_token is not null
      else true
    end
  );

-- person_id stays `not null`: registration creates the person first, and the account attaches to it (D141).

comment on table platform.auth_flow is
  'One-time codes standing between a request and its confirmation: Finobo''s own, or the identity tenant''s held by continuation token. Backend-only: no customer grant.';
