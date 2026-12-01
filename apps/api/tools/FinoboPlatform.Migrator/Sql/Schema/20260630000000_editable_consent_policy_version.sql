-- PLAT-142: schedulable consent policy versions without future migrations.
-- Versions live in a private registry; go-live is an explicit effective_from
-- timestamptz (Europe/Copenhagen for legal copy). Ops schedule / edit / cancel
-- via service_role RPCs only — do not INSERT/UPDATE/DELETE the table directly.
--
-- Version names: vDD-MM-YYYY (e.g. v25-06-2026). The name is a label; activation
-- time is always effective_from, not derived from the name.
--
-- p_changed_by is operator-supplied (free text) for SQL/service_role callers today.
-- When an API admin path is added, derive the actor from auth in the backend.
--
-- Already-live rows (effective_from <= now(), not cancelled) are immutable.
-- Only future, non-cancelled rows may be updated or cancelled.

create table platform.consent_policy_version (
  id uuid primary key default gen_random_uuid(),
  policy_version text not null unique
    check (policy_version ~ '^v\d{2}-\d{2}-\d{4}$'),
  effective_from timestamptz not null,
  created_at timestamptz not null default now(),
  created_by text not null,
  updated_at timestamptz,
  updated_by text,
  change_reason text,
  cancelled_at timestamptz,
  cancelled_by text,
  constraint consent_policy_version_cancel_chk check (
    (cancelled_at is null and cancelled_by is null)
    or (cancelled_at is not null and cancelled_by is not null)
  )
);

-- One active go-live timestamp among non-cancelled schedules.
create unique index consent_policy_version_effective_from_active_uidx
  on platform.consent_policy_version (effective_from)
  where cancelled_at is null;

alter table platform.consent_policy_version enable row level security;

revoke all on table platform.consent_policy_version from public, anon, authenticated;

-- Seed the version that previously lived as a hardcoded constant.
insert into platform.consent_policy_version (
  policy_version,
  effective_from,
  created_by,
  change_reason
)
values (
  'v25-06-2026',
  timestamptz '2026-06-25 00:00:00+02',
  'Mike Møller Madsen',
  'Initial seed from PLAT-142 migration (replaces hardcoded 2026-06-25)'
);

-- SECURITY DEFINER: reads the RLS-locked registry. append_consent_event
-- (also definer) calls this; an INVOKER reader would run as authenticated and
-- see no row under RLS.
create or replace function platform.get_current_consent_policy_version()
  returns text
  language plpgsql
  stable
  security definer
  set search_path = ''
as $$
declare
  v_version text;
begin
  select policy_version
    into v_version
    from platform.consent_policy_version
   where cancelled_at is null
     and effective_from <= now()
   order by effective_from desc
   limit 1;

  if v_version is null then
    -- 55000 (not P0002): append_consent_event maps P0002 to "complete signup" in the API.
    raise exception 'consent policy version not configured' using errcode = '55000';
  end if;

  return v_version;
end;
$$;

-- Called only from append_consent_event (also SECURITY DEFINER). Do not expose
-- as a client RPC over the Data API.
revoke all on function platform.get_current_consent_policy_version()
  from public, anon, authenticated;

-- Point append_consent_event at the renamed reader (body otherwise unchanged).
create or replace function platform.append_consent_event(
  p_consent_type text,
  p_granted boolean,
  p_source text default 'preference_center'
)
  returns platform.consent_event
  language plpgsql
  security definer
  set search_path = ''
as $$
declare
  v_person_id uuid;
  v_row platform.consent_event;
begin
  if (select auth.uid()) is null then
    raise exception 'authentication required' using errcode = '28000';
  end if;

  select id
    into v_person_id
    from platform.person
   where auth_user_id = (select auth.uid());

  if v_person_id is null then
    raise exception 'person not found' using errcode = 'P0002';
  end if;

  if p_consent_type is null then
    raise exception 'p_consent_type must not be null' using errcode = '22004';
  end if;
  if p_granted is null then
    raise exception 'p_granted must not be null' using errcode = '22004';
  end if;
  if p_source is null then
    raise exception 'p_source must not be null' using errcode = '22004';
  end if;

  insert into platform.consent_event
    (person_id, consent_type, granted, source, policy_version)
  values (
    v_person_id,
    p_consent_type,
    p_granted,
    p_source,
    platform.get_current_consent_policy_version()
  )
  returning * into v_row;

  return v_row;
end;
$$;

grant execute on function platform.append_consent_event(text, boolean, text) to authenticated;

drop function if exists platform.current_consent_policy_version();

create or replace function platform.schedule_consent_policy_version(
  p_policy_version text,
  p_effective_from timestamptz,
  p_changed_by text,
  p_change_reason text default null
)
  returns platform.consent_policy_version
  language plpgsql
  security definer
  set search_path = ''
as $$
declare
  v_version text := nullif(btrim(p_policy_version), '');
  v_changed_by text := nullif(btrim(p_changed_by), '');
  v_row platform.consent_policy_version;
begin
  if v_version is null then
    raise exception 'p_policy_version must not be empty' using errcode = '22023';
  end if;

  if v_version !~ '^v\d{2}-\d{2}-\d{4}$' then
    raise exception 'p_policy_version must match vDD-MM-YYYY' using errcode = '22023';
  end if;

  if p_effective_from is null then
    raise exception 'p_effective_from must not be null' using errcode = '22004';
  end if;

  if v_changed_by is null then
    raise exception 'p_changed_by must not be empty' using errcode = '22023';
  end if;

  insert into platform.consent_policy_version (
    policy_version,
    effective_from,
    created_by,
    change_reason
  )
  values (
    v_version,
    p_effective_from,
    v_changed_by,
    p_change_reason
  )
  returning * into v_row;

  return v_row;
end;
$$;

create or replace function platform.update_scheduled_consent_policy_version(
  p_id uuid,
  p_changed_by text,
  p_policy_version text default null,
  p_effective_from timestamptz default null,
  p_change_reason text default null
)
  returns platform.consent_policy_version
  language plpgsql
  security definer
  set search_path = ''
as $$
declare
  v_changed_by text := nullif(btrim(p_changed_by), '');
  v_new_version text := nullif(btrim(p_policy_version), '');
  v_row platform.consent_policy_version;
begin
  if p_id is null then
    raise exception 'p_id must not be null' using errcode = '22004';
  end if;

  if v_changed_by is null then
    raise exception 'p_changed_by must not be empty' using errcode = '22023';
  end if;

  if v_new_version is not null and v_new_version !~ '^v\d{2}-\d{2}-\d{4}$' then
    raise exception 'p_policy_version must match vDD-MM-YYYY' using errcode = '22023';
  end if;

  -- Update keeps the row scheduled; use schedule_consent_policy_version for
  -- immediate (past/now) activation.
  if p_effective_from is not null and p_effective_from <= now() then
    raise exception 'p_effective_from must be in the future' using errcode = '22023';
  end if;

  select *
    into v_row
    from platform.consent_policy_version
   where id = p_id
     for update;

  if not found then
    raise exception 'consent policy version not found' using errcode = 'P0002';
  end if;

  if v_row.cancelled_at is not null then
    raise exception 'cancelled consent policy versions cannot be updated' using errcode = '55000';
  end if;

  if v_row.effective_from <= now() then
    raise exception 'active or past consent policy versions are immutable' using errcode = '55000';
  end if;

  if v_new_version is null and p_effective_from is null and p_change_reason is null then
    raise exception 'nothing to update' using errcode = '22023';
  end if;

  update platform.consent_policy_version
     set policy_version = coalesce(v_new_version, policy_version),
         effective_from = coalesce(p_effective_from, effective_from),
         change_reason = coalesce(p_change_reason, change_reason),
         updated_at = now(),
         updated_by = v_changed_by
   where id = p_id
  returning * into v_row;

  return v_row;
end;
$$;

create or replace function platform.cancel_scheduled_consent_policy_version(
  p_id uuid,
  p_changed_by text,
  p_change_reason text default null
)
  returns platform.consent_policy_version
  language plpgsql
  security definer
  set search_path = ''
as $$
declare
  v_changed_by text := nullif(btrim(p_changed_by), '');
  v_row platform.consent_policy_version;
begin
  if p_id is null then
    raise exception 'p_id must not be null' using errcode = '22004';
  end if;

  if v_changed_by is null then
    raise exception 'p_changed_by must not be empty' using errcode = '22023';
  end if;

  select *
    into v_row
    from platform.consent_policy_version
   where id = p_id
     for update;

  if not found then
    raise exception 'consent policy version not found' using errcode = 'P0002';
  end if;

  if v_row.cancelled_at is not null then
    raise exception 'consent policy version is already cancelled' using errcode = '55000';
  end if;

  if v_row.effective_from <= now() then
    raise exception 'active or past consent policy versions cannot be cancelled' using errcode = '55000';
  end if;

  update platform.consent_policy_version
     set cancelled_at = now(),
         cancelled_by = v_changed_by,
         change_reason = coalesce(p_change_reason, change_reason),
         updated_at = now(),
         updated_by = v_changed_by
   where id = p_id
  returning * into v_row;

  return v_row;
end;
$$;

revoke all on function platform.schedule_consent_policy_version(text, timestamptz, text, text)
  from public, anon, authenticated;
grant execute on function platform.schedule_consent_policy_version(text, timestamptz, text, text)
  to service_role;

revoke all on function platform.update_scheduled_consent_policy_version(uuid, text, text, timestamptz, text)
  from public, anon, authenticated;
grant execute on function platform.update_scheduled_consent_policy_version(uuid, text, text, timestamptz, text)
  to service_role;

revoke all on function platform.cancel_scheduled_consent_policy_version(uuid, text, text)
  from public, anon, authenticated;
grant execute on function platform.cancel_scheduled_consent_policy_version(uuid, text, text)
  to service_role;
