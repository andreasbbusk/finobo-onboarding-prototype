-- The password reset is now written, so its credential is pinned like a registration's.

-- `else true`: with `else false` an unknown kind violates both constraints and Postgres picks
-- which one to name.
alter table platform.auth_flow
  drop constraint auth_flow_credential_by_kind_chk,
  add constraint auth_flow_credential_by_kind_chk check (
    case kind
      when 'email_change' then secret_hash is not null and continuation_token is null
      when 'sign_up' then secret_hash is null and continuation_token is not null
      when 'password_reset' then secret_hash is null and continuation_token is not null
      else true
    end
  );
