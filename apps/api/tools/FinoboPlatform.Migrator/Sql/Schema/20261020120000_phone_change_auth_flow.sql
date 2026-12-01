-- A signed-in phone change keeps its texted code as a phone_change row: the new number in subject,
-- the code's digest in secret_hash.

alter table platform.auth_flow
  drop constraint auth_flow_kind_credential_chk,
  add constraint auth_flow_kind_credential_chk check (
    case kind
      when 'email_change_current' then secret_hash is not null and continuation_token is null
      when 'email_change' then secret_hash is not null and continuation_token is null
      when 'phone_change' then secret_hash is not null and continuation_token is null
      when 'sign_up' then secret_hash is null and continuation_token is not null
      when 'invite_sign_up' then secret_hash is null and continuation_token is not null
      when 'onboarding_sign_up' then secret_hash is null and continuation_token is not null
      when 'password_reset' then secret_hash is null and continuation_token is not null
      else false
    end
  );
