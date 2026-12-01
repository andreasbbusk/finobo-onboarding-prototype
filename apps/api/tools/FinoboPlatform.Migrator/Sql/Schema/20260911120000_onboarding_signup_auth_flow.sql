-- The funnel's registration gets its own kind: confirmed at the other endpoint, either flow
-- reaches a state no later request can repair.

alter table platform.auth_flow
  drop constraint auth_flow_kind_chk,
  add constraint auth_flow_kind_chk check (
    kind in ('email_change', 'sign_up', 'onboarding_sign_up', 'password_reset')
  );

-- `else true` for the reason the previous script gives.
alter table platform.auth_flow
  drop constraint auth_flow_credential_by_kind_chk,
  add constraint auth_flow_credential_by_kind_chk check (
    case kind
      when 'email_change' then secret_hash is not null and continuation_token is null
      when 'sign_up' then secret_hash is null and continuation_token is not null
      when 'onboarding_sign_up' then secret_hash is null and continuation_token is not null
      when 'password_reset' then secret_hash is null and continuation_token is not null
      else true
    end
  );
