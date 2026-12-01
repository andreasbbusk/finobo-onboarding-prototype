-- OTP verification confirms auth.users.phone_confirmed_at via the API (not person.phone_verified).

-- ---------------------------------------------------------------------------
-- verify_onboarding_otp: retry-safe; does not write verification to person
-- ---------------------------------------------------------------------------

-- Return type changes from text to jsonb; CREATE OR REPLACE cannot do that.
drop function if exists platform.verify_onboarding_otp(uuid, text, integer);

create or replace function platform.verify_onboarding_otp(
  p_person_id uuid,
  p_code_hash text,
  p_max_attempts integer
)
  returns jsonb
  language plpgsql
  security definer
  set search_path = ''
as $$
declare
  v_otp record;
  v_pending record;
begin
  if p_person_id is null then
    raise exception 'p_person_id must not be null' using errcode = '22004';
  end if;
  if p_code_hash is null or length(p_code_hash) = 0 then
    raise exception 'p_code_hash must not be empty' using errcode = '22023';
  end if;
  if p_max_attempts is null or p_max_attempts <= 0 then
    raise exception 'p_max_attempts must be positive' using errcode = '22023';
  end if;

  perform 1 from platform.person where id = p_person_id for update;
  if not found then
    raise exception 'person not found' using errcode = 'P0002';
  end if;

  -- Idempotent retry after GoTrue finalization failed: same hash already verified.
  select id, phone, code_hash, attempts, verified_at
    into v_pending
    from platform.onboarding_otp
   where person_id = p_person_id
     and verified_at is not null
     and code_hash = p_code_hash
     and send_failed_at is null
   order by verified_at desc
   limit 1;

  if found then
    return jsonb_build_object('status', 'verified_pending_auth', 'phone', v_pending.phone);
  end if;

  select id, phone, code_hash, attempts
    into v_otp
    from platform.onboarding_otp
   where person_id = p_person_id
     and verified_at is null
     and superseded_at is null
     and send_failed_at is null
     and expires_at > now()
   limit 1;

  if not found then
    return jsonb_build_object('status', 'no_active_code');
  end if;

  if v_otp.attempts >= p_max_attempts then
    return jsonb_build_object('status', 'locked');
  end if;

  update platform.onboarding_otp
     set attempts = attempts + 1
   where id = v_otp.id;

  if v_otp.code_hash <> p_code_hash then
    return jsonb_build_object('status', 'invalid');
  end if;

  update platform.onboarding_otp
     set verified_at = now()
   where id = v_otp.id;

  return jsonb_build_object('status', 'verified', 'phone', v_otp.phone);
end;
$$;

comment on function platform.verify_onboarding_otp(uuid, text, integer) is
  'Atomically verifies an OTP for a person. Returns {status, phone?}. Does not mutate person — Auth phone confirmation is applied by the API. Service-role only.';

revoke execute on function platform.verify_onboarding_otp(uuid, text, integer)
  from public, anon, authenticated;

grant execute on function platform.verify_onboarding_otp(uuid, text, integer)
  to service_role;

-- ---------------------------------------------------------------------------
-- handle_auth_user_updated: mirror contact + touch person on phone confirmation
-- ---------------------------------------------------------------------------

create or replace function platform.handle_auth_user_updated()
  returns trigger
  language plpgsql
  security definer
  set search_path = ''
as $$
begin
  if new.email is distinct from old.email
     or new.phone is distinct from old.phone
     or new.phone_confirmed_at is distinct from old.phone_confirmed_at then
    update platform.person
       set email = new.email,
           phone = new.phone,
           updated_at = now()
     where auth_user_id = new.id;
  end if;
  return new;
end;
$$;

create or replace trigger on_auth_user_updated
  after update of email, phone, phone_confirmed_at on auth.users
  for each row execute function platform.handle_auth_user_updated();
