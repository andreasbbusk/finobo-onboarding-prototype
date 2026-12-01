-- PLAT-17: atomic merge of an anonymous onboarding person into a claimed person.
--
-- When a visitor who has been onboarding anonymously verifies ownership of an
-- existing account, everything the anonymous person accumulated must move to the
-- real person and the anonymous rows must disappear. Doing this from the API as a
-- sequence of PostgREST calls is not atomic: a failure mid-merge leaves links
-- half-moved and, worse, deletes source rows with nothing migrated. This function
-- performs the whole merge in a single transaction with set-based statements.
--
-- Atomicity note: there is deliberately no BEGIN/COMMIT here — a Postgres
-- `function` is forbidden from doing transaction control. The guarantee comes
-- from the call site: `.rpc()` invokes this as a single `select` statement, and
-- Postgres wraps any standalone statement in an implicit transaction. So all
-- statements below either commit together or, if any one raises, roll back
-- together. (The `begin ... end` below is plpgsql block syntax, not a
-- transaction.)
--
-- Service-role / admin only: it operates on two arbitrary person rows, so it
-- cannot derive identity from auth.uid(). The caller (apps/api auth service) is
-- responsible for authorizing the merge before invoking it.

create or replace function platform.merge_onboarding_person(
  p_from_person_id uuid,
  p_to_person_id uuid
)
  returns void
  language plpgsql
  security definer
  set search_path = ''
as $$
begin
  if p_from_person_id is null then
    raise exception 'p_from_person_id must not be null' using errcode = '22004';
  end if;
  if p_to_person_id is null then
    raise exception 'p_to_person_id must not be null' using errcode = '22004';
  end if;

  -- Merging a person into itself would delete the very rows we mean to keep.
  if p_from_person_id = p_to_person_id then
    return;
  end if;

  -- Many-to-many links: copy to the target (skipping pairs it already has),
  -- then drop the source's links.
  insert into platform.property_person (property_id, person_id)
  select property_id, p_to_person_id
    from platform.property_person
   where person_id = p_from_person_id
  on conflict (property_id, person_id) do nothing;

  delete from platform.property_person where person_id = p_from_person_id;

  insert into platform.loan_person (loan_id, person_id)
  select loan_id, p_to_person_id
    from platform.loan_person
   where person_id = p_from_person_id
  on conflict (loan_id, person_id) do nothing;

  delete from platform.loan_person where person_id = p_from_person_id;

  -- Owned rows: re-point at the target person.
  update platform.goal
     set person_id = p_to_person_id
   where person_id = p_from_person_id;

  update platform.calculator_audit
     set person_id = p_to_person_id
   where person_id = p_from_person_id;

  update platform.onboarding_otp
     set person_id = p_to_person_id
   where person_id = p_from_person_id;
end;
$$;

grant execute on function platform.merge_onboarding_person(uuid, uuid) to service_role;
