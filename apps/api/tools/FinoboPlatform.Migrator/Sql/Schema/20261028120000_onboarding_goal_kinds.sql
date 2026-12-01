-- A goal is one of the onboarding purposes and carries no amount or horizon.
-- Every stored goal is dummy data and nothing is in production, so they go rather than convert.

-- Truncate, not delete: forced row level security would hide every row from a delete run as the owner.
truncate platform.goal;

alter table platform.goal
  drop column target_amount,
  drop column horizon_months,
  drop constraint goal_kind_chk,
  add constraint goal_kind_chk check (
    kind in ('renovation', 'investing', 'room', 'purchase', 'overview', 'move', 'other')
  );

-- Dropped rather than replaced: finobo_definer owns it on a hardened database, so finobo_owner's replace fails
-- with 42501, while owning the schema lets it drop it.
drop function platform.save_onboarding_goals(uuid, jsonb);

-- Created as finobo_owner, as every new definer function is, so the hardening hands it to finobo_definer.
create function platform.save_onboarding_goals(
  p_person_id uuid,
  p_goals jsonb
)
  returns void
  language plpgsql
  security definer
  set search_path = ''
as $$
begin
  if p_person_id is null then
    raise exception 'p_person_id must not be null' using errcode = '22004';
  end if;
  -- Non-empty enforced here too so a replace can never wipe goals to zero.
  if p_goals is null or jsonb_typeof(p_goals) <> 'array' or jsonb_array_length(p_goals) = 0 then
    raise exception 'p_goals must be a non-empty jsonb array' using errcode = '22023';
  end if;
  perform platform.assert_onboarding_person_writable(p_person_id);

  -- The guard admits only a person still onboarding, so every goal row belongs to this run.
  delete from platform.goal where person_id = p_person_id;

  insert into platform.goal (person_id, kind, free_text)
  select p_person_id, g.kind, g.free_text
    from jsonb_to_recordset(p_goals) as g(
      kind text,
      free_text text
    );
end;
$$;

comment on function platform.save_onboarding_goals(uuid, jsonb) is
  'Atomically replaces a person''s goal set (hard delete + insert). Idempotent per submitted set. Service-role only.';

revoke execute on function platform.save_onboarding_goals(uuid, jsonb)
  from public, authenticated;

grant execute on function platform.save_onboarding_goals(uuid, jsonb)
  to service_role;
