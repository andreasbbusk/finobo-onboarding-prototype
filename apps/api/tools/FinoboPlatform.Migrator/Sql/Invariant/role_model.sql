-- Fails the run when the role model has drifted, because the failure is otherwise silent: a
-- definer function outside the backend policy reads zero rows under forced RLS.

do $$
declare
  breaches text[] := '{}';
  detail text;
begin
  select string_agg(c.relname, ', ' order by c.relname) into detail
    from pg_catalog.pg_class as c
    join pg_catalog.pg_namespace as n on n.oid = c.relnamespace
   where n.nspname = 'platform'
     and c.relkind in ('r', 'p')
     and not (c.relrowsecurity and c.relforcerowsecurity);

  if detail is not null then
    breaches := breaches || format('tables without forced row level security: %s', detail);
  end if;

  select string_agg(format('%s owned by %s', c.relname, pg_get_userbyid(c.relowner)), ', ' order by c.relname)
    into detail
    from pg_catalog.pg_class as c
    join pg_catalog.pg_namespace as n on n.oid = c.relnamespace
   where n.nspname = 'platform'
     and c.relkind in ('r', 'p')
     and pg_get_userbyid(c.relowner) <> 'finobo_owner';

  if detail is not null then
    breaches := breaches || format('tables not owned by finobo_owner: %s', detail);
  end if;

  -- One policy naming both roles, rather than two: a table reachable by only one of them
  -- is the silent half-failure, and counting policies per role would not see it.
  select string_agg(c.relname, ', ' order by c.relname) into detail
    from pg_catalog.pg_class as c
    join pg_catalog.pg_namespace as n on n.oid = c.relnamespace
   where n.nspname = 'platform'
     and c.relkind in ('r', 'p')
     and 1 <> (
       select count(*)
         from pg_catalog.pg_policy as p
        where p.polrelid = c.oid
          and p.polcmd = '*'
          and p.polpermissive
          and array(select pg_get_userbyid(role)::text from unnest(p.polroles) as role order by 1)
              = array['finobo_definer', 'service_role']::text[]);

  if detail is not null then
    breaches := breaches || format('tables without exactly one backend policy: %s', detail);
  end if;

  -- A policy does not replace a grant: without these the definer's functions are refused.
  select string_agg(c.relname, ', ' order by c.relname) into detail
    from pg_catalog.pg_class as c
    join pg_catalog.pg_namespace as n on n.oid = c.relnamespace
   where n.nspname = 'platform'
     and c.relkind in ('r', 'p')
     and not (has_table_privilege('finobo_definer', c.oid, 'select')
              and has_table_privilege('finobo_definer', c.oid, 'insert')
              and has_table_privilege('finobo_definer', c.oid, 'update')
              and has_table_privilege('finobo_definer', c.oid, 'delete'));

  if detail is not null then
    breaches := breaches || format(
      'tables finobo_definer cannot write, so the functions it owns are refused: %s', detail);
  end if;

  select string_agg(format('%s owned by %s', p.oid::regprocedure, pg_get_userbyid(p.proowner)), ', ' order by p.oid::regprocedure::text)
    into detail
    from pg_catalog.pg_proc as p
    join pg_catalog.pg_namespace as n on n.oid = p.pronamespace
   where n.nspname = 'platform'
     and p.prosecdef
     and pg_get_userbyid(p.proowner) <> 'finobo_definer';

  if detail is not null then
    breaches := breaches || format('security definer functions not owned by finobo_definer: %s', detail);
  end if;

  select string_agg(rolname, ', ' order by rolname) into detail
    from pg_catalog.pg_roles
   where rolname in ('authenticated', 'service_role', 'finobo_app', 'finobo_owner', 'finobo_definer')
     and rolbypassrls;

  if detail is not null then
    breaches := breaches || format(
      'roles holding BYPASSRLS, which puts them outside every policy: %s', detail);
  end if;

  if cardinality(breaches) > 0 then
    raise exception 'The role model is violated: %', array_to_string(breaches, '; ');
  end if;
end
$$;
