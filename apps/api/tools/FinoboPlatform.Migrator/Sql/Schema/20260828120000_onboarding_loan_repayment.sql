-- PLAT-313: a repayment profile on an onboarding loan (afdrag / afdragsfri).
--
-- The values are the wire values the contract publishes, so they stay Danish:
-- `afdrag` is an amortising loan, `afdragsfri` an interest-only one. The check
-- constraint is the single source of truth for the pair — save_onboarding_loans
-- deliberately does not restate it, exactly as it does not restate
-- loan_category_chk.
--
-- The function below is the definition from 20260731130000_onboarding_registration
-- with four repayment lines added: the recordset column list the loan insert reads,
-- that insert's column list and select, and its ON CONFLICT update. Everything else
-- is byte-identical, and reproducing the whole body is what `create or replace`
-- requires — there is no ALTER FUNCTION that patches a statement.

alter table platform.loan
  add column repayment text check (repayment in ('afdrag', 'afdragsfri'));

comment on column platform.loan.repayment is
  'Whether the loan is on an amortising (afdrag) or interest-only (afdragsfri) profile.';

create or replace function platform.save_onboarding_loans(
  p_person_id uuid,
  p_loans jsonb,
  p_property_id uuid default null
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
  if p_loans is null or jsonb_typeof(p_loans) <> 'array' or jsonb_array_length(p_loans) = 0 then
    raise exception 'p_loans must be a non-empty jsonb array' using errcode = '22023';
  end if;
  if exists (
    select 1 from jsonb_to_recordset(p_loans) as l(id uuid) where l.id is null
  ) then
    raise exception 'every p_loans row must carry an id' using errcode = '22004';
  end if;
  if (select count(*) from jsonb_to_recordset(p_loans) as l(id uuid))
     <> (select count(distinct l.id) from jsonb_to_recordset(p_loans) as l(id uuid)) then
    raise exception 'p_loans must not contain duplicate ids' using errcode = '22023';
  end if;

  perform platform.assert_onboarding_person_writable(p_person_id);

  -- Ownership guard: a supplied id that exists but is not linked to this
  -- person would otherwise be overwritten by the ON CONFLICT revive below.
  if exists (
    select 1
      from jsonb_to_recordset(p_loans) as l(id uuid)
      join platform.loan lo on lo.id = l.id
     where not exists (
       select 1
         from platform.loan_person lp
        where lp.loan_id = lo.id
          and lp.person_id = p_person_id
     )
  ) then
    raise exception 'a supplied loan id belongs to another person' using errcode = '42501';
  end if;

  -- Hybrid replace of the person's active loans (see header comment).
  update platform.loan lo
     set deleted_at = now(),
         deleted_reason = 'onboarding_resubmit'
   where lo.deleted_at is null
     and lo.id in (
       select lp.loan_id from platform.loan_person lp where lp.person_id = p_person_id
     )
     and exists (
       select 1 from platform.calculator_result_loan crl where crl.loan_id = lo.id
     );

  delete from platform.loan lo
   where lo.deleted_at is null
     and lo.id in (
       select lp.loan_id from platform.loan_person lp where lp.person_id = p_person_id
     )
     and not exists (
       select 1 from platform.calculator_result_loan crl where crl.loan_id = lo.id
     );

  insert into platform.loan (
    id, property_id, category, remaining_debt, interest_rate, remaining_term_years, rate_type, repayment, note
  )
  select
    l.id, p_property_id, l.category, l.remaining_debt, l.interest_rate,
    l.remaining_term_years, l.rate_type, l.repayment, l.note
    from jsonb_to_recordset(p_loans) as l(
      id uuid,
      category text,
      remaining_debt numeric(12, 2),
      interest_rate numeric(10, 4),
      remaining_term_years integer,
      rate_type text,
      repayment text,
      note text
    )
  on conflict (id) do update set
    property_id = excluded.property_id,
    category = excluded.category,
    remaining_debt = excluded.remaining_debt,
    interest_rate = excluded.interest_rate,
    remaining_term_years = excluded.remaining_term_years,
    rate_type = excluded.rate_type,
    repayment = excluded.repayment,
    note = excluded.note,
    deleted_at = null,
    deleted_reason = null;

  insert into platform.loan_person (loan_id, person_id)
  select l.id, p_person_id
    from jsonb_to_recordset(p_loans) as l(id uuid)
  on conflict do nothing;

  -- Replace mortgage detail for the submitted set: a revived loan may have
  -- changed category, so delete-then-insert is the clean form.
  delete from platform.mortgage_loan
   where loan_id in (select l.id from jsonb_to_recordset(p_loans) as l(id uuid));

  insert into platform.mortgage_loan (
    loan_id, variable_subtype, other_variable_rate_type, refinancing_date
  )
  select l.id, l.variable_subtype, l.other_variable_rate_type, l.refinancing_date
    from jsonb_to_recordset(p_loans) as l(
      id uuid,
      category text,
      variable_subtype text,
      other_variable_rate_type text,
      refinancing_date timestamptz
    )
   where l.category = 'realkredit';
end;
$$;

comment on function platform.save_onboarding_loans(uuid, jsonb, uuid) is
  'Atomically replaces a person''s loan set with links and mortgage detail. Hard-deletes superseded loans unless calculator results reference them (those are soft-deleted). Service-role only.';

-- Re-asserted rather than relied upon: create or replace keeps existing grants,
-- but this migration must land the same privileges on a database where the
-- function was created fresh (functions default to execute for public).
revoke execute on function platform.save_onboarding_loans(uuid, jsonb, uuid)
  from public, anon, authenticated;

grant execute on function platform.save_onboarding_loans(uuid, jsonb, uuid)
  to service_role;
