-- PLAT-177: OTP hardening — phone binding, atomic attempts, quota integrity.
--
-- The OTP flow is the KYC gate behind requireVerifiedPhone. Previously:
--   * verify accepted an arbitrary client-supplied phone and flipped
--     person.phone_verified for it (phone-binding gap);
--   * the attempt counter was read in Node and written back as a computed
--     value, so concurrent verifies could exceed the 5-attempt lock;
--   * several unverified codes could coexist per person;
--   * a failed SMS send still consumed a slot of the 3-per-15-min send quota.
--
-- This migration moves issuance and verification into two atomic functions and
-- adds the schema to support them:
--   * onboarding_otp.superseded_at — a new code invalidates all previous ones;
--   * onboarding_otp.send_failed_at — a code whose SMS never went out; excluded
--     from the send quota and never verifiable;
--   * a partial unique index enforcing at most ONE active code per person;
--   * issue_onboarding_otp / verify_onboarding_otp, both serialized per person
--     by locking the person row FIRST (identical lock order — no deadlock).
--
-- Invariant established here (decided in PLAT-177): verify takes no phone.
-- On success person.phone is set to the phone the code was actually sent to,
-- and phone_verified = true — so phone_verified guarantees person.phone is a
-- number the user proved control of at verify time. This is also the intended
-- authorized phone-change flow for claimed users: proving control of a new
-- number via OTP is the authorization.
--
-- Atomicity note: there is deliberately no BEGIN/COMMIT here — a Postgres
-- `function` is forbidden from doing transaction control. The guarantee comes
-- from the call site: `.rpc()` invokes each function as a single `select`
-- statement, and Postgres wraps any standalone statement in an implicit
-- transaction.
--
-- GDPR: raise messages name the offending parameter only and never interpolate
-- its value — phone numbers and code hashes must not surface in
-- PostgrestError.message (which reaches pino and Sentry).

-- ---------------------------------------------------------------------------
-- Columns
-- ---------------------------------------------------------------------------

alter table platform.onboarding_otp
  add column superseded_at timestamptz,
  add column send_failed_at timestamptz;

comment on column platform.onboarding_otp.superseded_at is
  'Set when a newer code was issued for the person; a superseded code can never verify.';
comment on column platform.onboarding_otp.send_failed_at is
  'Set when the SMS provider reported delivery failure; excluded from the send quota and never verifiable.';

-- Backfill before the unique index below: only the newest unverified code per
-- person may stay active — supersede the rest.
update platform.onboarding_otp
   set superseded_at = now()
 where verified_at is null
   and id not in (
     select distinct on (person_id) id
       from platform.onboarding_otp
      where verified_at is null
      order by person_id, created_at desc
   );

-- At most one active (verifiable) code per person, enforced by the database.
create unique index onboarding_otp_one_active_per_person_idx
  on platform.onboarding_otp (person_id)
  where verified_at is null and superseded_at is null and send_failed_at is null;

-- ---------------------------------------------------------------------------
-- merge_onboarding_person: supersede the source person's active code before
-- re-pointing rows, or the merge collides with the target's active code on the
-- new unique index and the whole claim flow fails with 23505. An in-flight
-- code is meaningless after a claim anyway (the user just proved account
-- ownership through a stronger factor).
-- ---------------------------------------------------------------------------

create or replace function platform.merge_onboarding_person(
  p_from_person_id uuid,
  p_to_person_id uuid
)
  returns void
  language plpgsql
  security definer
  set search_path = ''
as $$
begin
  if p_from_person_id is null then
    raise exception 'p_from_person_id must not be null' using errcode = '22004';
  end if;
  if p_to_person_id is null then
    raise exception 'p_to_person_id must not be null' using errcode = '22004';
  end if;

  -- Merging a person into itself would delete the very rows we mean to keep.
  if p_from_person_id = p_to_person_id then
    return;
  end if;

  -- Many-to-many links: copy to the target (skipping pairs it already has),
  -- then drop the source's links.
  insert into platform.property_person (property_id, person_id)
  select property_id, p_to_person_id
    from platform.property_person
   where person_id = p_from_person_id
  on conflict (property_id, person_id) do nothing;

  delete from platform.property_person where person_id = p_from_person_id;

  insert into platform.loan_person (loan_id, person_id)
  select loan_id, p_to_person_id
    from platform.loan_person
   where person_id = p_from_person_id
  on conflict (loan_id, person_id) do nothing;

  delete from platform.loan_person where person_id = p_from_person_id;

  -- Owned rows: re-point at the target person.
  update platform.goal
     set person_id = p_to_person_id
   where person_id = p_from_person_id;

  update platform.calculator_audit
     set person_id = p_to_person_id
   where person_id = p_from_person_id;

  -- The source's active OTP code (if any) dies here so the moved rows cannot
  -- collide with the target's active code on the one-active-per-person index.
  update platform.onboarding_otp
     set superseded_at = now()
   where person_id = p_from_person_id
     and verified_at is null
     and superseded_at is null
     and send_failed_at is null;

  update platform.onboarding_otp
     set person_id = p_to_person_id
   where person_id = p_from_person_id;
end;
$$;

comment on function platform.merge_onboarding_person(uuid, uuid) is
  'Atomically moves everything an anonymous onboarding person accumulated onto a claimed person. Supersedes the source''s active OTP code before re-pointing. Service-role only.';

-- The original migration granted service_role but never revoked the PUBLIC
-- execute that Postgres gives new functions by default — with the platform
-- schema exposed through PostgREST that made this security-definer merge
-- callable by anon/authenticated. Close it.
revoke execute on function platform.merge_onboarding_person(uuid, uuid)
  from public, anon, authenticated;

grant execute on function platform.merge_onboarding_person(uuid, uuid)
  to service_role;

-- ---------------------------------------------------------------------------
-- issue_onboarding_otp: quota check + supersede + insert, atomically.
--
-- Locks the person row first, which serializes it against itself and against
-- verify_onboarding_otp for the same person (same lock order in both). The
-- quota counts every non-failed send in the window — including superseded and
-- expired ones — so re-requesting codes cannot exceed p_max_sends. Rows whose
-- SMS never went out (send_failed_at) do not count: a provider hiccup must not
-- burn the user's quota. Returns ('rate_limited', null) without touching
-- anything (the previous active code stays live), or ('ok', <new row id>).
-- ---------------------------------------------------------------------------

create or replace function platform.issue_onboarding_otp(
  p_person_id uuid,
  p_phone text,
  p_code_hash text,
  p_ttl_seconds integer,
  p_max_sends integer,
  p_window_seconds integer
)
  returns table (status text, otp_id uuid)
  language plpgsql
  security definer
  set search_path = ''
as $$
declare
  v_recent_sends integer;
  v_otp_id uuid;
begin
  if p_person_id is null then
    raise exception 'p_person_id must not be null' using errcode = '22004';
  end if;
  if p_phone is null or length(trim(p_phone)) = 0 then
    raise exception 'p_phone must not be empty' using errcode = '22023';
  end if;
  if p_code_hash is null or length(p_code_hash) = 0 then
    raise exception 'p_code_hash must not be empty' using errcode = '22023';
  end if;
  if p_ttl_seconds is null or p_ttl_seconds <= 0 then
    raise exception 'p_ttl_seconds must be positive' using errcode = '22023';
  end if;
  if p_max_sends is null or p_max_sends <= 0 then
    raise exception 'p_max_sends must be positive' using errcode = '22023';
  end if;
  if p_window_seconds is null or p_window_seconds <= 0 then
    raise exception 'p_window_seconds must be positive' using errcode = '22023';
  end if;

  -- Serialize all OTP work for this person (same first lock as verify).
  perform 1 from platform.person where id = p_person_id for update;
  if not found then
    raise exception 'person not found' using errcode = 'P0002';
  end if;

  select count(*)
    into v_recent_sends
    from platform.onboarding_otp
   where person_id = p_person_id
     and created_at > now() - make_interval(secs => p_window_seconds)
     and send_failed_at is null;

  if v_recent_sends >= p_max_sends then
    return query select 'rate_limited'::text, null::uuid;
    return;
  end if;

  -- A new code invalidates every previous one. No expiry predicate on purpose:
  -- an expired-but-active row still occupies the unique-index slot and must be
  -- cleared here for the insert below to succeed.
  update platform.onboarding_otp
     set superseded_at = now()
   where person_id = p_person_id
     and verified_at is null
     and superseded_at is null
     and send_failed_at is null;

  insert into platform.onboarding_otp (person_id, phone, code_hash, expires_at)
  values (p_person_id, p_phone, p_code_hash, now() + make_interval(secs => p_ttl_seconds))
  returning id into v_otp_id;

  return query select 'ok'::text, v_otp_id;
end;
$$;

comment on function platform.issue_onboarding_otp(uuid, text, text, integer, integer, integer) is
  'Atomically enforces the send quota, supersedes previous codes and inserts a new OTP for the person. Returns (rate_limited, null) or (ok, otp_id). Service-role only.';

revoke execute on function platform.issue_onboarding_otp(uuid, text, text, integer, integer, integer)
  from public, anon, authenticated;

grant execute on function platform.issue_onboarding_otp(uuid, text, text, integer, integer, integer)
  to service_role;

-- ---------------------------------------------------------------------------
-- verify_onboarding_otp: attempt-locked, phone-binding verification.
--
-- Locks the person row FIRST (identical lock order to issue_onboarding_otp —
-- locking the OTP row first would deadlock against a concurrent issue, which
-- takes person → OTP rows). Every call against the active code consumes one
-- attempt under the lock, so the p_max_attempts cap holds exactly even under
-- parallel brute-force. 'no_active_code' and 'invalid' are distinct statuses
-- for the caller's logs only — the API maps both to the same client-facing
-- message so code existence cannot be enumerated.
--
-- On success person.phone is bound to the phone this code was sent to and
-- phone_verified is set — the two writes commit atomically with verified_at.
-- ---------------------------------------------------------------------------

create or replace function platform.verify_onboarding_otp(
  p_person_id uuid,
  p_code_hash text,
  p_max_attempts integer
)
  returns text
  language plpgsql
  security definer
  set search_path = ''
as $$
declare
  v_otp record;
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

  -- Serialize all OTP work for this person (same first lock as issue).
  perform 1 from platform.person where id = p_person_id for update;
  if not found then
    raise exception 'person not found' using errcode = 'P0002';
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
    return 'no_active_code';
  end if;

  if v_otp.attempts >= p_max_attempts then
    return 'locked';
  end if;

  -- Every guess against this code costs an attempt, correct ones included.
  update platform.onboarding_otp
     set attempts = attempts + 1
   where id = v_otp.id;

  if v_otp.code_hash <> p_code_hash then
    return 'invalid';
  end if;

  update platform.onboarding_otp
     set verified_at = now()
   where id = v_otp.id;

  update platform.person
     set phone = v_otp.phone,
         phone_verified = true
   where id = p_person_id;
  if not found then
    raise exception 'person not found' using errcode = 'P0002';
  end if;

  return 'verified';
end;
$$;

comment on function platform.verify_onboarding_otp(uuid, text, integer) is
  'Atomically consumes one verify attempt against the person''s single active OTP and, on a hash match, binds person.phone to the code''s phone and sets phone_verified. Returns verified | invalid | locked | no_active_code. Also the authorized phone-change flow for claimed users. Service-role only.';

revoke execute on function platform.verify_onboarding_otp(uuid, text, integer)
  from public, anon, authenticated;

grant execute on function platform.verify_onboarding_otp(uuid, text, integer)
  to service_role;
