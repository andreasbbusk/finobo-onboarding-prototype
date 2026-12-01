-- PLAT-795: platform.loan.monthly_payment — what each loan costs each month today, as the onboarding calculation
-- worked it out. The run's total stays in calculator_result_refinancing.current_monthly_payment.

alter table platform.loan
  add column monthly_payment numeric(14, 2);

comment on column platform.loan.monthly_payment is
  'What the loan costs each month today, in whole kroner, from the onboarding calculation that wrote the row. Null on a row written without one.';

-- Replaced to write the new column. As the connecting administrator: on a hardened database finobo_definer owns
-- this function, so finobo_owner's replace fails with 42501.
reset role;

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

  -- Loans are only ever soft-deleted; the ON CONFLICT revive below brings a re-submitted id back with its new values.
  update platform.loan lo
     set deleted_at = now(),
         deleted_reason = 'onboarding_resubmit'
   where lo.deleted_at is null
     and lo.id in (
       select lp.loan_id from platform.loan_person lp where lp.person_id = p_person_id
     );

  insert into platform.loan (
    id, property_id, category, remaining_debt, interest_rate, remaining_term_years, rate_type, repayment, note,
    monthly_payment
  )
  select
    l.id, p_property_id, l.category, l.remaining_debt, l.interest_rate,
    l.remaining_term_years, l.rate_type, l.repayment, l.note, l.monthly_payment
    from jsonb_to_recordset(p_loans) as l(
      id uuid,
      category text,
      remaining_debt numeric(12, 2),
      interest_rate numeric(10, 4),
      remaining_term_years integer,
      rate_type text,
      repayment text,
      note text,
      monthly_payment numeric(14, 2)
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
    monthly_payment = excluded.monthly_payment,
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
