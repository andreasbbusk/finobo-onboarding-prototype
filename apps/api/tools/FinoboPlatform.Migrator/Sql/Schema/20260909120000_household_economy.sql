-- PLAT-251: platform.economy, and the cap/provisioning triggers around it.
--
-- Adds the income table (one row per recorded gross/net pair, current =
-- latest by (created_at, id)), its read-only RLS (writes are service_role
-- through HouseholdRepository, same as household/person), and the triggers
-- that hold invariants no single-row CHECK can express: the household member
-- caps (2 adults, 10 children), an adult never becoming a child, a child
-- never getting an economy row, and older rows staying frozen. Amounts on the
-- latest row may be corrected; the five-day choice lives in PersonFieldRules,
-- not here. A linked adult has no economy row until a write sends a pair.

-- =============================================================================
-- platform.economy
-- =============================================================================

create table platform.economy (
  id uuid primary key default gen_random_uuid(),
  person_id uuid not null references platform.person (id) on delete cascade,
  created_at timestamptz not null default clock_timestamp(),
  gross_income_monthly numeric(12, 2) not null default 0,
  net_income_monthly numeric(12, 2) not null default 0,
  constraint economy_gross_in_range
    check (gross_income_monthly >= 0 and gross_income_monthly <= 10000000),
  constraint economy_net_in_range
    check (net_income_monthly >= 0 and net_income_monthly <= 10000000),
  constraint economy_net_within_gross
    check (net_income_monthly <= gross_income_monthly)
);

comment on table platform.economy is
  'Income history per adult. One row is one recorded gross/net pair; current is the latest by (created_at, id). Amounts on the latest row may be corrected in place; older rows stay. No previous_* columns — history is the other rows for that person_id.';
comment on column platform.economy.created_at is
  'When this pair was written. Storage/order only, not a GET field: orders the history arrays and decides which row is current. clock_timestamp() so two inserts in one transaction never share a stamp.';
comment on constraint economy_gross_in_range on platform.economy is
  'Matches PersonFieldRules.MaxIncomeMonthlyDkk (10 000 000). numeric(12,2) alone would allow negatives and amounts above the product cap.';
comment on constraint economy_net_in_range on platform.economy is
  'Matches PersonFieldRules.MaxIncomeMonthlyDkk (10 000 000).';
comment on column platform.person.job_title is
  'Identity/employment field. Income lives on platform.economy, adults only.';

create index economy_person_created_at on platform.economy (person_id, created_at, id);

alter table platform.economy enable row level security;

grant select on table platform.economy to authenticated;

create policy "economy: select household" on platform.economy
  for select to authenticated
  using (
    exists (
      select 1
        from platform.person
       where person.id = economy.person_id
         and person.household_id = platform.current_household_id()
    )
  );

-- No write policies. Writes are service_role through HouseholdRepository, not
-- an RLS-guarded path — same as platform.household and platform.person.

-- =============================================================================
-- platform.enforce_household_member_cap() — at most 2 adults, 10 children
-- =============================================================================

-- Locks the household row first so two concurrent inserts cannot both count
-- under the cap under READ COMMITTED. HouseholdRepository takes the same lock
-- before it writes; this is the backstop when a statement bypasses that path.
create or replace function platform.enforce_household_member_cap()
  returns trigger
  language plpgsql
  security definer
  set search_path = ''
as $$
declare
  v_cap integer := case when new.is_child then 10 else 2 end;
  v_count integer;
begin
  perform 1
    from platform.household
   where id = new.household_id
     for update;

  select count(*)
    into v_count
    from platform.person
   where household_id = new.household_id
     and is_child = new.is_child;

  if v_count > v_cap then
    raise exception 'household % already has the maximum of % %',
      new.household_id,
      v_cap,
      case when new.is_child then 'children' else 'adults' end
      using errcode = '23514';
  end if;

  return new;
end;
$$;

comment on function platform.enforce_household_member_cap() is
  'Refuses an insert/update that would leave a household with more than 2 adults or 10 children. FOR UPDATE on household serializes concurrent writers. Counts include the row just written, since the AFTER ROW trigger fires after it lands.';

create trigger person_enforce_household_cap
  after insert or update of household_id, is_child on platform.person
  for each row
  when (new.household_id is not null)
  execute function platform.enforce_household_member_cap();

-- =============================================================================
-- platform.enforce_economy_person_not_child() — a child never gets a row
-- =============================================================================

create or replace function platform.enforce_economy_person_not_child()
  returns trigger
  language plpgsql
  security definer
  set search_path = ''
as $$
declare
  v_is_child boolean;
begin
  select is_child
    into v_is_child
    from platform.person
   where id = new.person_id;

  if v_is_child then
    raise exception 'person % is a child and must not have an economy row', new.person_id
      using errcode = '23514';
  end if;

  return new;
end;
$$;

comment on function platform.enforce_economy_person_not_child() is
  'Refuses platform.economy for a person whose is_child is true. Income lives only on adults.';

create trigger economy_enforce_person_not_child
  before insert on platform.economy
  for each row execute function platform.enforce_economy_person_not_child();

-- =============================================================================
-- Latest amounts may be corrected; older rows stay. DELETE only with the person
-- =============================================================================

-- Direct DELETE is refused. Person delete sets finobo.economy_cascade so the
-- same statement can remove the rows. An adult cannot become a child. A child
-- stays a child (age does not flip is_child) and never gets an economy row.
create or replace function platform.refuse_economy_delete()
  returns trigger
  language plpgsql
  security definer
  set search_path = ''
as $$
begin
  if pg_catalog.current_setting('finobo.economy_cascade', true) is distinct from 'on' then
    raise exception 'platform.economy rows may only be deleted with their person'
      using errcode = '23514';
  end if;

  return old;
end;
$$;

comment on function platform.refuse_economy_delete() is
  'Refuses a DELETE of platform.economy unless finobo.economy_cascade is on, which only the person-side triggers set.';

create trigger economy_refuse_delete
  before delete on platform.economy
  for each row execute function platform.refuse_economy_delete();

create or replace function platform.refuse_economy_rewrite()
  returns trigger
  language plpgsql
  security definer
  set search_path = ''
as $$
declare
  v_latest_id uuid;
begin
  if new.id is distinct from old.id
     or new.person_id is distinct from old.person_id
     or new.created_at is distinct from old.created_at then
    raise exception 'platform.economy history columns cannot be rewritten'
      using errcode = '23514';
  end if;

  select economy.id
    into v_latest_id
    from platform.economy
   where economy.person_id = old.person_id
   order by economy.created_at desc, economy.id desc
   limit 1;

  if old.id is distinct from v_latest_id then
    raise exception 'only the latest platform.economy row may be corrected'
      using errcode = '23514';
  end if;

  return new;
end;
$$;

comment on function platform.refuse_economy_rewrite() is
  'Allows an update of gross and net on the latest platform.economy row for a person. Refuses a change of id, person_id or created_at, and refuses an update of any older row.';

create trigger economy_refuse_rewrite
  before update on platform.economy
  for each row execute function platform.refuse_economy_rewrite();

create or replace function platform.drop_person_economy()
  returns trigger
  language plpgsql
  security definer
  set search_path = ''
as $$
begin
  perform pg_catalog.set_config('finobo.economy_cascade', 'on', true);
  delete from platform.economy
   where person_id = old.id;

  return old;
end;
$$;

comment on function platform.drop_person_economy() is
  'Removes economy rows for a person about to be deleted. Sets finobo.economy_cascade so refuse_economy_delete allows the wipe.';

create trigger person_drop_economy_on_delete
  before delete on platform.person
  for each row execute function platform.drop_person_economy();

-- =============================================================================
-- An adult cannot become a child
-- =============================================================================

-- The row stays an adult with its economy. Unlink is a separate action.
-- Age does not flip is_child; a child over 18 is still a child and has no economy.
create or replace function platform.refuse_adult_becoming_child()
  returns trigger
  language plpgsql
  security definer
  set search_path = ''
as $$
begin
  raise exception 'an adult cannot become a child'
    using errcode = '23514';
end;
$$;

comment on function platform.refuse_adult_becoming_child() is
  'Refuses UPDATE that would set is_child on an adult. The person is left as they were.';

create trigger person_refuse_adult_becoming_child
  before update of is_child on platform.person
  for each row
  when (new.is_child and not old.is_child)
  execute function platform.refuse_adult_becoming_child();

-- create function grants execute to public. These are security definer, so that
-- grant is revoked: a client role must not see them in the catalogue. The
-- trigger still runs as the function owner.
revoke execute on function platform.enforce_household_member_cap() from public, authenticated;
revoke execute on function platform.enforce_economy_person_not_child() from public, authenticated;
revoke execute on function platform.refuse_economy_delete() from public, authenticated;
revoke execute on function platform.refuse_economy_rewrite() from public, authenticated;
revoke execute on function platform.drop_person_economy() from public, authenticated;
revoke execute on function platform.refuse_adult_becoming_child() from public, authenticated;
