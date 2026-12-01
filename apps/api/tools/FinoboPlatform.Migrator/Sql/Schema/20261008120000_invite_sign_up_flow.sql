-- An invite sign-up is its own kind, so only it consults the invite table at confirm.
-- NOT VALID: no scan under this lock; 20261008120100 validates existing rows.
-- email_change_current stays in the case: a database that already applied
-- 20261019120000 still runs this earlier script, and dropping the constraint would
-- forbid that kind.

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
  ) not valid;
