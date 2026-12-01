-- Run as the administrator because the owner may not create roles. No role gets BYPASSRLS; the
-- backend passes row level security through a policy on each table instead.

do $$
begin
  if not exists (select from pg_catalog.pg_roles where rolname = 'anon') then
    create role anon nologin noinherit;
  end if;

  if not exists (select from pg_catalog.pg_roles where rolname = 'authenticated') then
    create role authenticated nologin noinherit;
  end if;

  if not exists (select from pg_catalog.pg_roles where rolname = 'service_role') then
    create role service_role nologin noinherit;
  end if;

  if not exists (select from pg_catalog.pg_roles where rolname = 'finobo_owner') then
    create role finobo_owner nologin;
  end if;

  if not exists (select from pg_catalog.pg_roles where rolname = 'finobo_definer') then
    create role finobo_definer nologin;
  end if;
end
$$;

-- Removing BYPASSRLS needs a role that holds it; where the administrator does not, the
-- role-model assertion reports the survivor.
do $$
declare
  attributed text;
begin
  if not (select coalesce(bool_or(rolbypassrls), false)
            from pg_catalog.pg_roles where rolname = current_user) then
    return;
  end if;

  for attributed in
    select rolname
      from pg_catalog.pg_roles
     where rolname in ('anon', 'authenticated', 'service_role', 'finobo_app', 'finobo_owner', 'finobo_definer')
       and rolbypassrls
  loop
    execute format('alter role %I with nobypassrls', attributed);
  end loop;
end
$$;

grant finobo_owner to current_user with set true;
grant finobo_definer to current_user with set true;

-- So the hardening script, running as finobo_owner, can hand the definer functions over.
-- `inherit false` because membership must not carry the definer's table privileges.
grant finobo_definer to finobo_owner with inherit false, set true;

-- `create schema platform` in the baseline script needs this, and the owner is not the
-- database's owner anywhere the runner runs.
do $$
begin
  execute format('grant create on database %I to finobo_owner', current_database());
end
$$;

-- NOINHERIT and owning nothing, so a query missing its RLS scope fails with 42501. Converged in
-- this order because `rolinherit` only defaults new memberships; the password is set per environment.
do $$
begin
  if exists (select from pg_catalog.pg_roles where rolname = 'finobo_app') then
    alter role finobo_app with login noinherit;
    revoke authenticated from finobo_app;
    revoke service_role from finobo_app;
  else
    create role finobo_app login noinherit;
  end if;
end
$$;

-- On PostgreSQL 16+ these default to `inherit false, set true` for a NOINHERIT member.
grant authenticated to finobo_app;
grant service_role to finobo_app;

-- `revoke` is grantor-scoped, so a membership another role granted survives it and keeps
-- inheriting. Checked rather than assumed; the message names the grantor the fix depends on.
do $$
declare
  drifted text;
begin
  select string_agg(
           granted.rolname || ' (granted by ' || grantor.rolname || ')',
           ', ' order by granted.rolname)
    into drifted
    from pg_catalog.pg_auth_members as membership
    join pg_catalog.pg_roles as member on member.oid = membership.member
    join pg_catalog.pg_roles as granted on granted.oid = membership.roleid
    join pg_catalog.pg_roles as grantor on grantor.oid = membership.grantor
   where member.rolname = 'finobo_app'
     and membership.inherit_option;

  if drifted is not null then
    raise exception
      'finobo_app still inherits %. It therefore holds privileges without set local role, and a forgotten RLS scope would fail open instead of failing with 42501. Revoke each membership as the role that granted it.',
      drifted;
  end if;
end
$$;
