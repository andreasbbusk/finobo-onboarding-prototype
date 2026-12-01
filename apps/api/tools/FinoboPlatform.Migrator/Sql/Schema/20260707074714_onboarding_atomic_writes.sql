-- PLAT-173: atomic onboarding multi-write flows + idempotent re-submits.
--
-- The API previously performed each onboarding flow as several separate
-- PostgREST statements (property + link + value; per-loan insert + link +
-- mortgage; contact update + consent events). A failure mid-sequence left
-- partial state: orphaned properties, loans without a loan_person link that
-- silently vanish from savings calculations, and — worst — person PII
-- persisted without its consent record. Each flow below is one function so all
-- of its writes commit or roll back together.
--
-- Atomicity note: there is deliberately no BEGIN/COMMIT here — a Postgres
-- `function` is forbidden from doing transaction control. The guarantee comes
-- from the call site: `.rpc()` invokes this as a single `select` statement, and
-- Postgres wraps any standalone statement in an implicit transaction. Any raise
-- (including FK 23503 / check 23514 violations from later inserts) rolls back
-- the earlier writes too.
--
-- Service-role / admin only: these write rows for an arbitrary person_id, so
-- they cannot derive identity from auth.uid(). The caller (apps/api onboarding
-- service) authorizes ownership via requirePersonId under the RLS client before
-- invoking them.
--
-- Onboarding-scoped invariant: every function refuses a person that is not
-- backed by an ANONYMOUS auth user. The wizard's replace/overwrite semantics
-- ("this submit is the complete current set") are only safe on the throwaway
-- anonymous wizard person, where every row belongs to the current wizard run.
-- A claimed account reaching these functions would have real account data
-- wiped/overwritten — the API returns 403 before calling them, and the guard
-- here makes the invariant hold for any caller.
--
-- GDPR: raise messages name the offending parameter only and never interpolate
-- its value — they surface in PostgrestError.message, which reaches pino and
-- Sentry via toDbErrorContext.

-- ---------------------------------------------------------------------------
-- assert_anonymous_onboarding_person: the shared onboarding-scoped guard (see
-- header). Persons with auth_user_id = null (post-GDPR-deletion) are rejected
-- too — they are not a live wizard session either.
-- ---------------------------------------------------------------------------

create or replace function platform.assert_anonymous_onboarding_person(
  p_person_id uuid
)
  returns void
  language plpgsql
  security definer
  set search_path = ''
as $$
begin
  if not exists (
    select 1
      from platform.person p
      join auth.users u on u.id = p.auth_user_id
     where p.id = p_person_id
       and u.is_anonymous
  ) then
    raise exception 'person is not an anonymous onboarding session' using errcode = '42501';
  end if;
end;
$$;

comment on function platform.assert_anonymous_onboarding_person(uuid) is
  'Raises 42501 unless the person is backed by an anonymous auth user — the onboarding RPCs'' replace/overwrite semantics are only safe on the throwaway wizard person. Service-role only.';

revoke execute on function platform.assert_anonymous_onboarding_person(uuid)
  from public, anon, authenticated;

grant execute on function platform.assert_anonymous_onboarding_person(uuid)
  to service_role;

-- ---------------------------------------------------------------------------
-- start_onboarding_session: property + person link + optional first valuation.
--
-- Always inserts — no reuse/replace semantics. Every start-session attempt runs
-- a fresh anonymous sign-in and therefore a fresh person (the web client
-- re-calls the action unconditionally on retry), so the person cannot already
-- own a property. A failed call leaves only the anon auth user + its empty,
-- PII-free person row, which a periodic anon-sweep job removes (intentional —
-- see onboarding.service.ts).
-- ---------------------------------------------------------------------------

create or replace function platform.start_onboarding_session(
  p_person_id uuid,
  p_property jsonb,
  p_estimated_value numeric default null,
  -- Deliberately no real default: a valuation without explicit provenance is a
  -- caller bug and must fail loudly, not be masked behind an assumed source.
  p_value_source text default null
)
  returns uuid
  language plpgsql
  security definer
  set search_path = ''
as $$
declare
  v_property_id uuid;
begin
  if p_person_id is null then
    raise exception 'p_person_id must not be null' using errcode = '22004';
  end if;
  if p_property is null or jsonb_typeof(p_property) <> 'object' then
    raise exception 'p_property must be a jsonb object' using errcode = '22023';
  end if;
  if p_estimated_value is not null
     and (p_value_source is null or length(trim(p_value_source)) = 0) then
    raise exception 'p_value_source must be provided when p_estimated_value is set'
      using errcode = '22004';
  end if;
  perform platform.assert_anonymous_onboarding_person(p_person_id);

  insert into platform.property (address, zip_code, city, property_type, square_meters)
  select r.address, r.zip_code, r.city, r.property_type, r.square_meters
    from jsonb_to_record(p_property) as r(
      address text,
      zip_code integer,
      city text,
      property_type text,
      square_meters integer
    )
  returning id into v_property_id;

  insert into platform.property_person (property_id, person_id)
  values (v_property_id, p_person_id);

  if p_estimated_value is not null then
    insert into platform.property_value (property_id, source, value)
    values (v_property_id, p_value_source, p_estimated_value);
  end if;

  return v_property_id;
end;
$$;

comment on function platform.start_onboarding_session(uuid, jsonb, numeric, text) is
  'Atomically creates an onboarding property, its person link, and the optional initial valuation. Returns the property id. Service-role only.';

-- Postgres grants execute on new functions to PUBLIC by default, and the
-- platform schema is PostgREST-exposed — lock this down to the backend only.
revoke execute on function platform.start_onboarding_session(uuid, jsonb, numeric, text)
  from public, anon, authenticated;

grant execute on function platform.start_onboarding_session(uuid, jsonb, numeric, text)
  to service_role;

-- ---------------------------------------------------------------------------
-- save_onboarding_goals: replace-by-person (true override).
--
-- The wizard allows back-navigation, so each submit is the person's complete
-- current goal set. Nothing references goal rows, so the previous set is
-- hard-deleted — repeated forward/backward navigation leaves zero residue.
-- ---------------------------------------------------------------------------

create or replace function platform.save_onboarding_goals(
  p_person_id uuid,
  p_goals jsonb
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
  -- Non-empty enforced here too so a replace can never wipe goals to zero.
  if p_goals is null or jsonb_typeof(p_goals) <> 'array' or jsonb_array_length(p_goals) = 0 then
    raise exception 'p_goals must be a non-empty jsonb array' using errcode = '22023';
  end if;
  perform platform.assert_anonymous_onboarding_person(p_person_id);

  -- Safe precisely because of the guard above: on an anonymous wizard person,
  -- every goal row belongs to the current wizard run.
  delete from platform.goal where person_id = p_person_id;

  -- goal_kind_chk validates kind — the check constraint is the single source
  -- of truth for the taxonomy, so it is not duplicated here.
  insert into platform.goal (person_id, kind, target_amount, horizon_months, free_text)
  select p_person_id, g.kind, g.target_amount, g.horizon_months, g.free_text
    from jsonb_to_recordset(p_goals) as g(
      kind text,
      target_amount integer,
      horizon_months integer,
      free_text text
    );
end;
$$;

comment on function platform.save_onboarding_goals(uuid, jsonb) is
  'Atomically replaces a person''s goal set (hard delete + insert). Idempotent per submitted set. Service-role only.';

revoke execute on function platform.save_onboarding_goals(uuid, jsonb)
  from public, anon, authenticated;

grant execute on function platform.save_onboarding_goals(uuid, jsonb)
  to service_role;

-- ---------------------------------------------------------------------------
-- save_onboarding_loans: replace-by-person with a hybrid delete.
--
-- Each submit is the person's complete current loan set. Previous active loans
-- are hard-deleted (loan_person / mortgage_loan rows cascade) — EXCEPT loans
-- referenced by calculator_result_loan, whose FK is ON DELETE CASCADE: hard-
-- deleting those would silently erase the per-loan projections of prior
-- calculator runs and recreate the orphaned-audit anomaly PLAT-172 fixed. Those
-- are soft-deleted instead. In the common back-navigation case (no calculator
-- run yet) the replace leaves zero residue.
--
-- Every row in p_loans must carry an id: the caller generates missing ids so
-- the recordset is deterministic across the statements below. A re-submitted id
-- the person already owns is revived/updated via ON CONFLICT; an id belonging
-- to another person is rejected before any write.
-- ---------------------------------------------------------------------------

create or replace function platform.save_onboarding_loans(
  p_person_id uuid,
  p_loans jsonb,
  p_property_id uuid default null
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
  if p_loans is null or jsonb_typeof(p_loans) <> 'array' or jsonb_array_length(p_loans) = 0 then
    raise exception 'p_loans must be a non-empty jsonb array' using errcode = '22023';
  end if;
  if exists (
    select 1 from jsonb_to_recordset(p_loans) as l(id uuid) where l.id is null
  ) then
    raise exception 'every p_loans row must carry an id' using errcode = '22004';
  end if;
  if (select count(*) from jsonb_to_recordset(p_loans) as l(id uuid))
     <> (select count(distinct l.id) from jsonb_to_recordset(p_loans) as l(id uuid)) then
    raise exception 'p_loans must not contain duplicate ids' using errcode = '22023';
  end if;

  perform platform.assert_anonymous_onboarding_person(p_person_id);

  -- Ownership guard: a supplied id that exists but is not linked to this
  -- person would otherwise be overwritten by the ON CONFLICT revive below.
  if exists (
    select 1
      from jsonb_to_recordset(p_loans) as l(id uuid)
      join platform.loan lo on lo.id = l.id
     where not exists (
       select 1
         from platform.loan_person lp
        where lp.loan_id = lo.id
          and lp.person_id = p_person_id
     )
  ) then
    raise exception 'a supplied loan id belongs to another person' using errcode = '42501';
  end if;

  -- Hybrid replace of the person's active loans (see header comment).
  update platform.loan lo
     set deleted_at = now(),
         deleted_reason = 'onboarding_resubmit'
   where lo.deleted_at is null
     and lo.id in (
       select lp.loan_id from platform.loan_person lp where lp.person_id = p_person_id
     )
     and exists (
       select 1 from platform.calculator_result_loan crl where crl.loan_id = lo.id
     );

  delete from platform.loan lo
   where lo.deleted_at is null
     and lo.id in (
       select lp.loan_id from platform.loan_person lp where lp.person_id = p_person_id
     )
     and not exists (
       select 1 from platform.calculator_result_loan crl where crl.loan_id = lo.id
     );

  insert into platform.loan (
    id, property_id, category, remaining_debt, interest_rate, remaining_term_years, rate_type, note
  )
  select
    l.id, p_property_id, l.category, l.remaining_debt, l.interest_rate,
    l.remaining_term_years, l.rate_type, l.note
    from jsonb_to_recordset(p_loans) as l(
      id uuid,
      category text,
      remaining_debt numeric(12, 2),
      interest_rate numeric(10, 4),
      remaining_term_years integer,
      rate_type text,
      note text
    )
  on conflict (id) do update set
    property_id = excluded.property_id,
    category = excluded.category,
    remaining_debt = excluded.remaining_debt,
    interest_rate = excluded.interest_rate,
    remaining_term_years = excluded.remaining_term_years,
    rate_type = excluded.rate_type,
    note = excluded.note,
    deleted_at = null,
    deleted_reason = null;

  insert into platform.loan_person (loan_id, person_id)
  select l.id, p_person_id
    from jsonb_to_recordset(p_loans) as l(id uuid)
  on conflict do nothing;

  -- Replace mortgage detail for the submitted set: a revived loan may have
  -- changed category, so delete-then-insert is the clean form.
  delete from platform.mortgage_loan
   where loan_id in (select l.id from jsonb_to_recordset(p_loans) as l(id uuid));

  insert into platform.mortgage_loan (
    loan_id, variable_subtype, other_variable_rate_type, refinancing_date
  )
  select l.id, l.variable_subtype, l.other_variable_rate_type, l.refinancing_date
    from jsonb_to_recordset(p_loans) as l(
      id uuid,
      category text,
      variable_subtype text,
      other_variable_rate_type text,
      refinancing_date timestamptz
    )
   where l.category = 'realkredit';
end;
$$;

comment on function platform.save_onboarding_loans(uuid, jsonb, uuid) is
  'Atomically replaces a person''s loan set with links and mortgage detail. Hard-deletes superseded loans unless calculator results reference them (those are soft-deleted). Service-role only.';

revoke execute on function platform.save_onboarding_loans(uuid, jsonb, uuid)
  from public, anon, authenticated;

grant execute on function platform.save_onboarding_loans(uuid, jsonb, uuid)
  to service_role;

-- ---------------------------------------------------------------------------
-- save_contact_with_consents: person PII + consent events, together or not at
-- all. This flips the previous failure direction where contact PII was already
-- committed when a consent write failed. The non-empty p_consents check is the
-- DB-level guarantee that PII never lands without at least one consent event.
--
-- Distinct from platform.append_consent_event (preference center, derives the
-- person from auth.uid(), authenticated grant) — this one is service-role and
-- takes an explicit person id because it also updates the person row.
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
  select p_person_id, c.consent_type, c.granted, p_source, platform.current_consent_policy_version()
    from jsonb_to_recordset(p_consents) as c(
      consent_type text,
      granted boolean
    );
end;
$$;

comment on function platform.save_contact_with_consents(uuid, text, text, text, jsonb, text, text) is
  'Atomically saves onboarding contact details on person plus the accompanying consent events — PII is never persisted without its consent record. Service-role only.';

revoke execute on function platform.save_contact_with_consents(uuid, text, text, text, jsonb, text, text)
  from public, anon, authenticated;

grant execute on function platform.save_contact_with_consents(uuid, text, text, text, jsonb, text, text)
  to service_role;
