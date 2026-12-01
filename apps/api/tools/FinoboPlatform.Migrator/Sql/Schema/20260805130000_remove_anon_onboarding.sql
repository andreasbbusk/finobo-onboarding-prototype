-- Register-at-contact: drop anonymous onboarding helpers and person.phone_verified.
-- Phone confirmation moves to auth.users.phone_confirmed_at (see next migration).

-- ---------------------------------------------------------------------------
-- assert_onboarding_person_writable: non-anonymous users until phone confirmed
-- ---------------------------------------------------------------------------

create or replace function platform.assert_onboarding_person_writable(
  p_person_id uuid
)
  returns void
  language plpgsql
  security definer
  set search_path = ''
as $$
begin
  if exists (
    select 1
      from platform.person p
      join auth.users u on u.id = p.auth_user_id
     where p.id = p_person_id
       and not coalesce(u.is_anonymous, false)
       and u.phone_confirmed_at is null
  ) then
    return;
  end if;

  raise exception 'person is not writable for onboarding' using errcode = '42501';
end;
$$;

comment on function platform.assert_onboarding_person_writable(uuid) is
  'Allows onboarding writes only for registered users whose auth phone is not yet confirmed. Service-role only.';

-- ---------------------------------------------------------------------------
-- save_contact_with_consents: drop phone_verified mirror column
-- ---------------------------------------------------------------------------

create or replace function platform.save_contact_with_consents(
  p_person_id uuid,
  p_first_name text,
  p_last_name text,
  p_email text,
  p_consents jsonb,
  p_phone text default null,
  p_source text default 'signup_form'
)
  returns void
  language plpgsql
  security definer
  set search_path = ''
as $$
begin
  if p_person_id is null then
    raise exception 'p_person_id must not be null' using errcode = '22004';
  end if;
  if p_first_name is null or length(trim(p_first_name)) = 0 then
    raise exception 'p_first_name must not be empty' using errcode = '22004';
  end if;
  if p_last_name is null or length(trim(p_last_name)) = 0 then
    raise exception 'p_last_name must not be empty' using errcode = '22004';
  end if;
  if p_email is null or length(trim(p_email)) = 0 then
    raise exception 'p_email must not be empty' using errcode = '22004';
  end if;
  if p_consents is null or jsonb_typeof(p_consents) <> 'array' or jsonb_array_length(p_consents) = 0 then
    raise exception 'p_consents must be a non-empty jsonb array' using errcode = '22023';
  end if;
  perform platform.assert_onboarding_person_writable(p_person_id);

  update platform.person
     set first_name = p_first_name,
         last_name = p_last_name,
         email = p_email,
         phone = p_phone
   where id = p_person_id;

  if not found then
    raise exception 'person not found' using errcode = 'P0002';
  end if;

  -- Reader is get_current_consent_policy_version: 20260630000000 renamed it and
  -- dropped the old current_* name. plpgsql resolves bodies at call time, so the
  -- old name still migrates cleanly and only fails at runtime with 42883.
  insert into platform.consent_event (person_id, consent_type, granted, source, policy_version)
  select p_person_id, c.consent_type, c.granted, p_source, platform.get_current_consent_policy_version()
    from jsonb_to_recordset(p_consents) as c(
      consent_type text,
      granted boolean
    );
end;
$$;

-- ---------------------------------------------------------------------------
-- Drop legacy anonymous / claim helpers
-- ---------------------------------------------------------------------------

drop function if exists platform.assert_anonymous_onboarding_person(uuid);
drop function if exists platform.merge_onboarding_person(uuid, uuid);

alter table platform.person drop column if exists phone_verified;
