-- An email change proves the current address before the new one (D189), and that first stage is
-- its own kind, so its code can never be redeemed at the step that writes the directory.
-- invite_sign_up stays in the case: this script replaces the whole constraint, and that kind
-- already exists when the invite migration ran first.

-- Open email_change rows never proved the current address, so those changes have to start again.
-- Forced row level security hides the rows from the owner, so it is lifted for the delete alone.
alter table platform.auth_flow no force row level security;

delete from platform.auth_flow where kind = 'email_change';

alter table platform.auth_flow force row level security;

alter table platform.auth_flow
  drop constraint auth_flow_kind_credential_chk,
  add constraint auth_flow_kind_credential_chk check (
    case kind
      when 'email_change_current' then secret_hash is not null and continuation_token is null
      when 'email_change' then secret_hash is not null and continuation_token is null
      when 'sign_up' then secret_hash is null and continuation_token is not null
      when 'invite_sign_up' then secret_hash is null and continuation_token is not null
      when 'onboarding_sign_up' then secret_hash is null and continuation_token is not null
      when 'password_reset' then secret_hash is null and continuation_token is not null
      else false
    end
  );
