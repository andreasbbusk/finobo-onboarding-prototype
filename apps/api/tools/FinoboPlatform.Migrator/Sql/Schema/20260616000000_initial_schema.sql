-- The baseline schema (PLAT-111): the person-centric domain model.
--
-- This is the only script that starts from an empty database. Everything the
-- platform owns lives under the `platform` schema; `public` is left to Postgres.
--
-- Domains in this baseline:
--   1. Core — schema plumbing, person, consent
--   2. Property — property, property_person, property_value, resights_cache
--   3. Loan — loan, loan_person, mortgage_loan

-- =============================================================================
-- 1. Core — schema, RLS plumbing, person, consent
-- =============================================================================

create schema platform;

grant usage on schema platform to anon, authenticated, service_role;
revoke create on schema platform from public;

alter default privileges in schema platform grant all on tables to service_role;
alter default privileges in schema platform grant all on sequences to service_role;
alter default privileges in schema platform grant execute on functions to service_role;

-- Shared trigger helper: stamp `updated_at` on update.
create or replace function platform.set_updated_at()
  returns trigger
  language plpgsql
  security invoker
  set search_path = ''
as $$
begin
  new.updated_at = now();
  return new;
end;
$$;

-- platform.person — linked to auth.users via auth_user_id (nullable after account deletion).
create table platform.person (
  id uuid primary key default gen_random_uuid(),
  auth_user_id uuid unique references auth.users (id) on delete set null,
  first_name text,
  last_name text,
  address text,
  zip_code integer,
  city text,
  -- Mirror of auth.users contact details (source of truth: auth.users). Kept in
  -- sync by handle_new_user / handle_auth_user_updated and retained on account
  -- deletion so a retained person stays contactable (removed only by GDPR erasure).
  email text,
  phone text,
  created_at timestamptz not null default now(),
  updated_at timestamptz not null default now(),
  constraint person_zip_code_4_digits
    check (zip_code is null or (zip_code between 1000 and 9999))
);

alter table platform.person enable row level security;

grant select on table platform.person to authenticated;
grant update (first_name, last_name, address, zip_code, city)
  on table platform.person to authenticated;

create policy "person: select own" on platform.person
  for select to authenticated
  using ((select auth.uid()) = auth_user_id);

create policy "person: update own" on platform.person
  for update to authenticated
  using ((select auth.uid()) = auth_user_id)
  with check ((select auth.uid()) = auth_user_id);

create trigger person_set_updated_at
  before update on platform.person
  for each row execute function platform.set_updated_at();

-- Create a person row for every auth user (anonymous and permanent).
create or replace function platform.handle_new_user()
  returns trigger
  language plpgsql
  security definer
  set search_path = ''
as $$
declare
  meta_first_name text := nullif(btrim(new.raw_user_meta_data ->> 'first_name'), '');
  meta_last_name  text := nullif(btrim(new.raw_user_meta_data ->> 'last_name'), '');
begin
  insert into platform.person (auth_user_id, first_name, last_name, email, phone)
  values (new.id, meta_first_name, meta_last_name, new.email, new.phone)
  on conflict (auth_user_id) do nothing;
  return new;
end;
$$;

drop trigger if exists on_auth_user_created on auth.users;

create trigger on_auth_user_created
  after insert on auth.users
  for each row execute function platform.handle_new_user();

-- Keep the person contact mirror in sync when auth contact details change
-- (e.g. confirmed email update, future change-phone flow).
create or replace function platform.handle_auth_user_updated()
  returns trigger
  language plpgsql
  security definer
  set search_path = ''
as $$
begin
  if new.email is distinct from old.email or new.phone is distinct from old.phone then
    update platform.person
       set email = new.email,
           phone = new.phone
     where auth_user_id = new.id;
  end if;
  return new;
end;
$$;

drop trigger if exists on_auth_user_updated on auth.users;

create trigger on_auth_user_updated
  after update of email, phone on auth.users
  for each row execute function platform.handle_auth_user_updated();

-- Unlink person from deleted auth users; person row and related data (including
-- the mirrored email/phone) are retained until an explicit GDPR erasure
-- (service_role).
create or replace function platform.handle_auth_user_deleted()
  returns trigger
  language plpgsql
  security definer
  set search_path = ''
as $$
begin
  update platform.person
     set auth_user_id = null
   where auth_user_id = old.id;
  return old;
end;
$$;

drop trigger if exists on_auth_user_deleted on auth.users;

create trigger on_auth_user_deleted
  before delete on auth.users
  for each row execute function platform.handle_auth_user_deleted();

-- consent_event — GDPR-compliant append-only audit log.
create table platform.consent_event (
  id uuid primary key default gen_random_uuid(),
  person_id uuid not null references platform.person (id) on delete cascade,
  consent_type text not null,
  granted boolean not null,
  source text not null,
  policy_version text not null,
  consent_text text,
  created_at timestamptz not null default now(),
  constraint consent_event_consent_type_chk check (
    consent_type in (
      'marketing_information',
      'customer_service_communication',
      'one_to_one'
    )
  ),
  constraint consent_event_source_chk check (
    source in ('signup_form', 'preference_center', 'api')
  )
);

create index consent_event_person_idx
  on platform.consent_event (person_id, consent_type, created_at desc);

alter table platform.consent_event enable row level security;

grant select on table platform.consent_event to authenticated;

create policy "consent_event: select own" on platform.consent_event
  for select to authenticated
  using (
    person_id in (
      select id from platform.person where auth_user_id = (select auth.uid())
    )
  );

-- Current consent state derived from the latest event per (person, consent_type).
create view platform.consent
with (security_invoker = true) as
select distinct on (person_id, consent_type)
  person_id,
  consent_type,
  granted,
  created_at as decided_at,
  policy_version,
  source
from platform.consent_event
order by person_id, consent_type, created_at desc, id desc;

grant select on platform.consent to authenticated;

create or replace function platform.current_consent_policy_version()
  returns text
  language sql
  immutable
  set search_path = ''
as $$ select '2026-06-25'::text $$;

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
    platform.current_consent_policy_version()
  )
  returning * into v_row;

  return v_row;
end;
$$;

grant execute on function platform.append_consent_event(text, boolean, text) to authenticated;

-- =============================================================================
-- 2. Property
-- =============================================================================

create table platform.property (
  id uuid primary key default gen_random_uuid(),
  property_type text,
  square_meters integer,
  address text,
  zip_code integer,
  city text,
  created_at timestamptz not null default now(),
  updated_at timestamptz not null default now(),
  deleted_reason text,
  deleted_at timestamptz,
  constraint property_zip_code_4_digits
    check (zip_code is null or (zip_code between 1000 and 9999))
);

create trigger property_set_updated_at
  before update on platform.property
  for each row execute function platform.set_updated_at();

create table platform.property_person (
  property_id uuid not null references platform.property (id) on delete cascade,
  person_id uuid not null references platform.person (id) on delete cascade,
  primary key (property_id, person_id)
);

create table platform.property_value (
  id uuid primary key default gen_random_uuid(),
  property_id uuid not null references platform.property (id) on delete cascade,
  value numeric(12, 2) not null,
  source text not null check (
    source in ('user_input', 'bbr', 'resights', 'bank_appraisal')
  ),
  created_at timestamptz not null default now()
);

create table platform.resights_cache (
  id uuid primary key default gen_random_uuid(),
  address text not null,
  bbr_number text,
  property_data jsonb not null,
  created_at timestamptz not null default now(),
  expires_at timestamptz not null
);

alter table platform.property enable row level security;
alter table platform.property_person enable row level security;
alter table platform.property_value enable row level security;
alter table platform.resights_cache enable row level security;

grant select, update on table platform.property to authenticated;
grant select on table platform.property_person to authenticated;
grant select, insert on table platform.property_value to authenticated;
grant select on table platform.resights_cache to authenticated;

create policy "property: select own" on platform.property
  for select to authenticated
  using (
    deleted_at is null
    and id in (
      select pp.property_id
        from platform.property_person pp
       where pp.person_id in (
         select id from platform.person where auth_user_id = (select auth.uid())
       )
    )
  );

create policy "property: update own" on platform.property
  for update to authenticated
  using (
    id in (
      select pp.property_id
        from platform.property_person pp
       where pp.person_id in (
         select id from platform.person where auth_user_id = (select auth.uid())
       )
    )
  )
  with check (
    id in (
      select pp.property_id
        from platform.property_person pp
       where pp.person_id in (
         select id from platform.person where auth_user_id = (select auth.uid())
       )
    )
  );

create policy "property_person: select own" on platform.property_person
  for select to authenticated
  using (
    person_id in (
      select id from platform.person where auth_user_id = (select auth.uid())
    )
  );

create policy "property_value: select own" on platform.property_value
  for select to authenticated
  using (
    property_id in (
      select pp.property_id
        from platform.property_person pp
       where pp.person_id in (
         select id from platform.person where auth_user_id = (select auth.uid())
       )
    )
  );

create policy "property_value: insert own" on platform.property_value
  for insert to authenticated
  with check (
    property_id in (
      select pp.property_id
        from platform.property_person pp
       where pp.person_id in (
         select id from platform.person where auth_user_id = (select auth.uid())
       )
    )
  );

create policy "resights_cache: select all" on platform.resights_cache
  for select to authenticated
  using (true);

-- =============================================================================
-- 3. Loan
-- =============================================================================

create table platform.loan (
  id uuid primary key default gen_random_uuid(),
  property_id uuid references platform.property (id) on delete set null,
  category text,
  rate_type text check (rate_type in ('fast', 'variabel')),
  interest_rate numeric(10, 4),
  remaining_term_years integer,
  remaining_debt numeric(12, 2),
  interest_only_end_date timestamptz,
  note text,
  created_at timestamptz not null default now(),
  updated_at timestamptz not null default now(),
  deleted_reason text,
  deleted_at timestamptz
);

create trigger loan_set_updated_at
  before update on platform.loan
  for each row execute function platform.set_updated_at();

create table platform.loan_person (
  loan_id uuid not null references platform.loan (id) on delete cascade,
  person_id uuid not null references platform.person (id) on delete cascade,
  primary key (loan_id, person_id)
);

create table platform.mortgage_loan (
  loan_id uuid primary key references platform.loan (id) on delete cascade,
  variable_subtype text,
  other_variable_rate_type text,
  refinancing_date timestamptz
);

alter table platform.loan enable row level security;
alter table platform.loan_person enable row level security;
alter table platform.mortgage_loan enable row level security;

grant select, update on table platform.loan to authenticated;
grant select on table platform.loan_person to authenticated;
grant select, insert, update on table platform.mortgage_loan to authenticated;

create policy "loan: select own" on platform.loan
  for select to authenticated
  using (
    deleted_at is null
    and id in (
      select lp.loan_id
        from platform.loan_person lp
       where lp.person_id in (
         select id from platform.person where auth_user_id = (select auth.uid())
       )
    )
  );

create policy "loan: update own" on platform.loan
  for update to authenticated
  using (
    id in (
      select lp.loan_id
        from platform.loan_person lp
       where lp.person_id in (
         select id from platform.person where auth_user_id = (select auth.uid())
       )
    )
  )
  with check (
    id in (
      select lp.loan_id
        from platform.loan_person lp
       where lp.person_id in (
         select id from platform.person where auth_user_id = (select auth.uid())
       )
    )
  );

create policy "loan_person: select own" on platform.loan_person
  for select to authenticated
  using (
    person_id in (
      select id from platform.person where auth_user_id = (select auth.uid())
    )
  );

create policy "mortgage_loan: select own" on platform.mortgage_loan
  for select to authenticated
  using (
    loan_id in (
      select lp.loan_id
        from platform.loan_person lp
       where lp.person_id in (
         select id from platform.person where auth_user_id = (select auth.uid())
       )
    )
  );

create policy "mortgage_loan: insert own" on platform.mortgage_loan
  for insert to authenticated
  with check (
    loan_id in (
      select lp.loan_id
        from platform.loan_person lp
       where lp.person_id in (
         select id from platform.person where auth_user_id = (select auth.uid())
       )
    )
  );

create policy "mortgage_loan: update own" on platform.mortgage_loan
  for update to authenticated
  using (
    loan_id in (
      select lp.loan_id
        from platform.loan_person lp
       where lp.person_id in (
         select id from platform.person where auth_user_id = (select auth.uid())
       )
    )
  )
  with check (
    loan_id in (
      select lp.loan_id
        from platform.loan_person lp
       where lp.person_id in (
         select id from platform.person where auth_user_id = (select auth.uid())
       )
    )
  );

-- goal table intentionally deferred — kind taxonomy not yet finalised.
-- calculator domain intentionally deferred — confirm schema before adding.
