-- Nothing calls the table-backed OTP (its challenge is a signed cookie) and no scope enters anon; the
-- bootstrap still creates anon because earlier scripts grant to it.

drop table if exists platform.onboarding_otp;

-- As the administrator: finobo_owner's revoke on a definer-owned function would be a silent
-- no-op, and anon's usage on auth and the role itself are the administrator's to remove.
reset role;

drop function if exists platform.issue_onboarding_otp(uuid, text, text, integer, integer, integer);
drop function if exists platform.verify_onboarding_otp(uuid, text, integer);

-- D31: `create function` left EXECUTE on PUBLIC; the grant to authenticated is the one meant.
revoke execute on function platform.append_consent_event(text, boolean, text) from public;

-- Roles are cluster-wide: while another database on the server still grants anon anything,
-- dropping it would fail, so the last database to let go of it drops it.
do $$
declare
  anon_oid oid := (select oid from pg_catalog.pg_roles where rolname = 'anon');
begin
  if anon_oid is null then
    return;
  end if;

  revoke all on schema platform from anon;
  revoke all on schema auth from anon;

  if exists (
    select from pg_catalog.pg_shdepend
     where refclassid = 'pg_catalog.pg_authid'::regclass
       and refobjid = anon_oid
       and dbid <> (select oid from pg_catalog.pg_database where datname = current_database())
  ) then
    -- No raise notice: DbUp exposes no seam to Npgsql's notice event, so a kept anon is silent.
    return;
  end if;

  drop role anon;
end
$$;
