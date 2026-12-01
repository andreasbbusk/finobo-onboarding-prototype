-- PLAT-273: household schema — tables, person link, and read-only RLS.
--
-- Adds platform.household and the household link on platform.person
-- (household_id, is_child, is_part_time), plus the identity/employment
-- columns GET /household needs (date_of_birth, job_title, hired_on), their
-- constraints (NOT VALID — validated in a later migration so this transaction
-- does not hold a write lock across a table scan), and
-- platform.current_household_id() — the read-path helper every RLS policy in
-- this module composes with. The covering index is the next migration, so
-- the constraint validation that follows can use it. Writes go
-- through HouseholdRepository as service_role, not a SECURITY DEFINER RPC.

-- =============================================================================
-- platform.household
-- =============================================================================

create table platform.household (
  id uuid primary key default gen_random_uuid(),
  created_at timestamptz not null default now()
);

comment on table platform.household is
  'A household is nothing but its id — who belongs to it is recorded on platform.person.household_id. No updated_at: nothing writes this row after insert.';

alter table platform.household enable row level security;

grant select on table platform.household to authenticated;

-- =============================================================================
-- platform.person — the household link, plus identity/employment fields
-- =============================================================================

-- FK and checks are NOT VALID: new writes are checked immediately, existing
-- rows are scanned in 20260902120000_create_household.sql so this
-- ACCESS EXCLUSIVE / SHARE ROW EXCLUSIVE lock is not held across that scan.
-- platform.person is the signup table; a blocking validate here would stall
-- onboarding and profile writes on a live database.
alter table platform.person
  add column household_id uuid,
  add column is_child boolean not null default false,
  add column is_part_time boolean not null default false,
  add column date_of_birth date,
  add column job_title text,
  add column hired_on date,
  add constraint person_household_id_fkey
    foreign key (household_id) references platform.household (id) on delete set null
    not valid,
  add constraint person_is_part_time_child_only_chk
    check (not is_part_time or is_child)
    not valid,
  add constraint person_household_link_chk
    check (household_id is not null or (not is_child and not is_part_time))
    not valid;

comment on column platform.person.household_id is
  'The household this row belongs to, or null for an account not yet linked to one.';
comment on column platform.person.is_child is
  'Which array this row lands in on the wire: children[] when true, adults[] when false.';
comment on column platform.person.is_part_time is
  'Child-only attribute (person_is_part_time_child_only_chk). Defaults false; an adult row may never carry true.';
comment on column platform.person.job_title is
  'Identity/employment field — income itself lives in platform.economy, added in a later slice.';

-- =============================================================================
-- platform.current_household_id() — the RLS read-path helper
-- =============================================================================

-- SECURITY DEFINER: body runs as owner, so a person RLS policy calling this
-- does not recurse into person's own policies.
create or replace function platform.current_household_id()
  returns uuid
  language sql
  stable
  security definer
  set search_path = ''
as $$
  select household_id
    from platform.person
   where auth_user_id = (select auth.uid())
     and not is_child
$$;

comment on function platform.current_household_id() is
  'The caller''s household id when they are an adult, otherwise null. Children keep person: select own (themselves) but must not traverse to parents'' income and loans via household RLS.';

revoke execute on function platform.current_household_id() from public;
grant execute on function platform.current_household_id() to authenticated;

-- =============================================================================
-- RLS — read policies only. Every write in this module is a backend RPC.
-- =============================================================================

create policy "household: select household" on platform.household
  for select to authenticated
  using (id = platform.current_household_id());

-- Additive to "person: select own": any adult reads every member of the household.
create policy "person: select household" on platform.person
  for select to authenticated
  using (household_id = platform.current_household_id());

-- No write policies on household, no extra UPDATE grant on the new person columns.
-- Writes are SECURITY DEFINER RPCs so they can see rows the caller cannot.
