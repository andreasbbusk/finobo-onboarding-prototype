-- auth.uid() stays: all 18 customer policies resolve identity through it.

alter table platform.person
  add column phone_confirmed_at timestamptz,
  add column onboarding_completed_at timestamptz;

-- The unique index and the nullable column stay: a person may exist before an identity is attached.
alter table platform.person
  drop constraint if exists person_auth_user_id_fkey;

-- ---------------------------------------------------------------------------
-- The onboarding write window, closed by completing onboarding (D127)
-- ---------------------------------------------------------------------------

-- As the connecting administrator: finobo_owner owns neither auth.users nor, after hardening,
-- this function (measured 2026-09-08 in all three environments).
reset role;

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
     where p.id = p_person_id
       and p.onboarding_completed_at is null
  ) then
    return;
  end if;

  raise exception 'person is not writable for onboarding' using errcode = '42501';
end;
$$;

comment on function platform.assert_onboarding_person_writable(uuid) is
  'Allows onboarding writes until the person completes onboarding. Service-role only.';

-- ---------------------------------------------------------------------------
-- The identity provider's table leaves the schema
-- ---------------------------------------------------------------------------

-- Dropped, not left inert: a live trigger would write person rows behind the API, so a run
-- that cannot remove them has to fail here.
drop trigger if exists on_auth_user_created on auth.users;
drop trigger if exists on_auth_user_updated on auth.users;
drop trigger if exists on_auth_user_deleted on auth.users;

drop function if exists platform.handle_new_user();
drop function if exists platform.handle_auth_user_updated();
drop function if exists platform.handle_auth_user_deleted();

-- Only the bootstrap's stand-in, which the connecting role owns; a provider's table is left alone.
do $$
begin
  if to_regclass('auth.users') is not null
     and (select pg_catalog.pg_get_userbyid(relowner) from pg_catalog.pg_class
           where oid = 'auth.users'::regclass) = current_user
  then
    drop table auth.users;
  end if;
end
$$;
