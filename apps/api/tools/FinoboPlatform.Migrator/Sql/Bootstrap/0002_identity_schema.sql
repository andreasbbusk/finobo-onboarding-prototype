-- The `auth` schema the platform has foreign keys and triggers into. The stand-in table and
-- `auth.uid()` are created only where no identity provider already has.

create schema if not exists auth;

do $$
begin
  if to_regclass('auth.users') is not null then
    return;
  end if;

  create table auth.users (
    id uuid primary key,
    email text,
    phone text,
    phone_confirmed_at timestamptz,
    is_anonymous boolean not null default false,
    raw_user_meta_data jsonb
  );

  execute $body$
    create or replace function auth.uid()
      returns uuid
      language sql
      stable
    as $uid$
      select coalesce(
        nullif(current_setting('request.jwt.claim.sub', true), ''),
        (nullif(current_setting('request.jwt.claims', true), '')::jsonb ->> 'sub')
      )::uuid
    $uid$
  $body$;
end
$$;

-- The scope roles as well as the schema's own: every policy resolves identity through
-- `auth.uid()`, and a scope that cannot reach the schema cannot name the function either.
grant usage on schema auth to anon, authenticated, service_role, finobo_owner, finobo_definer;

-- `references` for the person foreign key, `trigger` for the three contact-mirroring
-- triggers, `select` for the definer functions that read the identity row.
grant references, trigger, select on table auth.users to finobo_owner;
grant select on table auth.users to finobo_definer;

-- Where the provider left RLS on with no policy, the onboarding gate would read no identity
-- rows and refuse every write. Deliberately not for `service_role`.
do $$
begin
  if not exists (
    select from pg_catalog.pg_policy
     where polrelid = 'auth.users'::regclass
       and polname = 'users: definer read'
  ) then
    create policy "users: definer read" on auth.users for select to finobo_definer using (true);
  end if;
end
$$;
