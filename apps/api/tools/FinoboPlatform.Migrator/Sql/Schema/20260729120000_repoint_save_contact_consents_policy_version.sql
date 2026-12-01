-- PLAT-142 follow-up: repoint save_contact_with_consents at the renamed
-- consent policy version reader.
--
-- 20260630000000_editable_consent_policy_version.sql renamed
-- platform.current_consent_policy_version() to
-- platform.get_current_consent_policy_version() and dropped the old name,
-- updating its only caller at the time (append_consent_event).
--
-- 20260707074714_onboarding_atomic_writes.sql landed independently and
-- introduced a second caller, save_contact_with_consents, still referencing the
-- dropped name. Postgres does not resolve plpgsql bodies at creation time, so
-- both migrations apply cleanly and the mismatch only surfaces at runtime as
-- 42883 (undefined_function) on the onboarding save-contact path.
--
-- Body is unchanged from 20260707074714 apart from the function name on the
-- policy_version column.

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
  perform platform.assert_anonymous_onboarding_person(p_person_id);

  update platform.person
     set first_name = p_first_name,
         last_name = p_last_name,
         email = p_email,
         phone = p_phone,
         phone_verified = false
   where id = p_person_id;

  if not found then
    raise exception 'person not found' using errcode = 'P0002';
  end if;

  -- consent_event_consent_type_chk / consent_event_source_chk validate the
  -- values; a violation rolls back the person update above.
  insert into platform.consent_event (person_id, consent_type, granted, source, policy_version)
  select p_person_id, c.consent_type, c.granted, p_source, platform.get_current_consent_policy_version()
    from jsonb_to_recordset(p_consents) as c(
      consent_type text,
      granted boolean
    );
end;
$$;

comment on function platform.save_contact_with_consents(uuid, text, text, text, jsonb, text, text) is
  'Atomically saves onboarding contact details on person plus the accompanying consent events — PII is never persisted without its consent record. Service-role only.';

-- Re-asserted rather than relied upon: create or replace keeps existing grants,
-- but this migration must land the same privileges on a database where the
-- function was created fresh (functions default to execute for public).
revoke execute on function platform.save_contact_with_consents(uuid, text, text, text, jsonb, text, text)
  from public, anon, authenticated;

grant execute on function platform.save_contact_with_consents(uuid, text, text, text, jsonb, text, text)
  to service_role;
