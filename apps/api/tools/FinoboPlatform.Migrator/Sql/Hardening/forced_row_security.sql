-- Decision E5: the backend roles reach past a caller's rows through a policy, not BYPASSRLS.
-- Driven by the catalogue, so later tables need no edit here; objects the owner does not own
-- are left to the role-model assertion.

-- Per object inside the owner filter: `grant … on all tables` raises 42501 on the first table
-- this role does not own, aborting the phase before the assertion can report it.
do $$
declare
  relation regclass;
  policy_name text;
begin
  for relation, policy_name in
    select c.oid::regclass, c.relname || ': backend full access'
      from pg_catalog.pg_class as c
      join pg_catalog.pg_namespace as n on n.oid = c.relnamespace
     where n.nspname = 'platform'
       and c.relkind in ('r', 'p')
       and pg_catalog.pg_get_userbyid(c.relowner) = 'finobo_owner'
  loop
    -- Enabled as well as forced: forcing removes the owner's exemption but does not turn
    -- row level security on, and a table that only forces it is still open to everyone.
    execute format('alter table %s enable row level security', relation);
    execute format('alter table %s force row level security', relation);
    execute format('drop policy if exists %I on %s', policy_name, relation);
    execute format(
      'create policy %I on %s for all to finobo_definer, service_role using (true) with check (true)',
      policy_name,
      relation);
    execute format('grant select, insert, update, delete on %s to finobo_definer', relation);
  end loop;
end
$$;

do $$
declare
  sequence_name regclass;
begin
  for sequence_name in
    select c.oid::regclass
      from pg_catalog.pg_class as c
      join pg_catalog.pg_namespace as n on n.oid = c.relnamespace
     where n.nspname = 'platform'
       and c.relkind = 'S'
       and pg_catalog.pg_get_userbyid(c.relowner) = 'finobo_owner'
  loop
    execute format('grant usage, select on sequence %s to finobo_definer', sequence_name);
  end loop;
end
$$;

-- `create` too: an object cannot be handed to a role that cannot create in its schema.
grant usage, create on schema platform to finobo_definer;

do $$
declare
  routine text;
begin
  for routine in
    select p.oid::regprocedure::text
      from pg_catalog.pg_proc as p
      join pg_catalog.pg_namespace as n on n.oid = p.pronamespace
     where n.nspname = 'platform'
       and p.prosecdef
       and pg_catalog.pg_get_userbyid(p.proowner) = 'finobo_owner'
  loop
    execute format('alter function %s owner to finobo_definer', routine);
  end loop;
end
$$;

