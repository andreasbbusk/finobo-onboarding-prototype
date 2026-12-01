-- One constraint instead of two (D160), so the `else` can refuse and every bad row fails
-- under one name.

alter table platform.auth_flow
  drop constraint auth_flow_kind_chk,
  drop constraint auth_flow_credential_by_kind_chk,
  add constraint auth_flow_kind_credential_chk check (
    case kind
      when 'email_change' then secret_hash is not null and continuation_token is null
      when 'sign_up' then secret_hash is null and continuation_token is not null
      when 'onboarding_sign_up' then secret_hash is null and continuation_token is not null
      when 'password_reset' then secret_hash is null and continuation_token is not null
      else false
    end
  );

