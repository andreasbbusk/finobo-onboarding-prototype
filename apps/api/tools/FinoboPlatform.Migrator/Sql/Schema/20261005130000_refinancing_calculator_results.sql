-- The audit keeps what recomputes a run, each loan with its id; calculator_result_refinancing keeps what it showed.
-- Nothing is in production, so the placeholder engine's runs go rather than convert: this engine cannot recompute them.

-- Truncate, not delete: forced row level security would hide every row from a delete run as the owner.
truncate platform.calculator_run cascade;

-- The engine writes no text; a narrative feature will keep its own.
alter table platform.calculator_audit
  drop column ai_narrative;

comment on table platform.calculator_audit is
  'The engine input and result of one calculator run, enough to recompute it. No customer grant and no customer policy.';

-- A run's figures are all its result keeps, and its audit names each loan it used by id. The table's policy,
-- grant, index and foreign keys go with it.
drop table platform.calculator_result_loan;

create table platform.calculator_result_refinancing (
  run_id uuid primary key references platform.calculator_run (id) on delete cascade,
  rules_version text not null,
  current_monthly_payment numeric(14, 2) not null,
  high_risk_monthly_payment numeric(14, 2) not null,
  low_risk_monthly_payment numeric(14, 2) not null,
  monthly_savings numeric(14, 2) not null,
  yearly_savings numeric(14, 2) not null,
  debt_reduction numeric(14, 2) not null,
  free_equity numeric(14, 2) not null
);

alter table platform.calculator_result_refinancing enable row level security;

grant select on table platform.calculator_result_refinancing to authenticated;

create policy "calculator_result_refinancing: select own" on platform.calculator_result_refinancing
  for select to authenticated
  using (
    run_id in (
      select run.id
        from platform.calculator_run run
       where run.person_id in (
         select id from platform.person where auth_user_id = (select auth.uid())
       )
    )
  );

comment on table platform.calculator_result_refinancing is
  'The figures one refinancing run showed, in whole kroner, and the rules version that produced them. The signed-in person may read their own rows.';

-- Dropped rather than replaced: its narrative and loan-row arguments go and a figures argument comes.
-- finobo_owner may drop it though finobo_definer owns it on a hardened database, because it owns the schema.
drop function platform.create_calculator_run(uuid, text, jsonb, jsonb, text, jsonb);

-- Created as finobo_owner, as every new definer function is, so the hardening hands it to finobo_definer.
create function platform.create_calculator_run(
  p_person_id uuid,
  p_calculator_key text,
  p_input jsonb,
  p_output jsonb,
  p_refinancing jsonb
)
  returns uuid
  language plpgsql
  security definer
  set search_path = ''
as $$
declare
  v_run_id uuid;
begin
  if p_person_id is null then
    raise exception 'p_person_id must not be null' using errcode = '22004';
  end if;
  if p_calculator_key is null or length(trim(p_calculator_key)) = 0 then
    raise exception 'p_calculator_key must not be empty' using errcode = '22004';
  end if;
  if p_input is null or p_output is null then
    raise exception 'p_input and p_output must not be null' using errcode = '22004';
  end if;
  if p_refinancing is null or jsonb_typeof(p_refinancing) <> 'object' then
    raise exception 'p_refinancing must be a jsonb object' using errcode = '22023';
  end if;

  insert into platform.calculator_run (person_id, calculator_key)
  values (p_person_id, p_calculator_key)
  returning id into v_run_id;

  insert into platform.calculator_audit (run_id, input, output)
  values (v_run_id, p_input, p_output);

  -- A key spelled differently from these columns reads as NULL, which every not-null column refuses.
  insert into platform.calculator_result_refinancing (
    run_id,
    rules_version,
    current_monthly_payment,
    high_risk_monthly_payment,
    low_risk_monthly_payment,
    monthly_savings,
    yearly_savings,
    debt_reduction,
    free_equity
  )
  select
    v_run_id,
    r.rules_version,
    r.current_monthly_payment,
    r.high_risk_monthly_payment,
    r.low_risk_monthly_payment,
    r.monthly_savings,
    r.yearly_savings,
    r.debt_reduction,
    r.free_equity
  from jsonb_to_record(p_refinancing) as r(
    rules_version text,
    current_monthly_payment numeric,
    high_risk_monthly_payment numeric,
    low_risk_monthly_payment numeric,
    monthly_savings numeric,
    yearly_savings numeric,
    debt_reduction numeric,
    free_equity numeric
  );

  return v_run_id;
end;
$$;

comment on function platform.create_calculator_run(uuid, text, jsonb, jsonb, jsonb) is
  'Atomically persists a calculator run, its audit and its refinancing figures. Returns the run id. Service-role only.';

revoke execute on function platform.create_calculator_run(uuid, text, jsonb, jsonb, jsonb)
  from public, authenticated;

grant execute on function platform.create_calculator_run(uuid, text, jsonb, jsonb, jsonb)
  to service_role;

-- Replaced because its choice between a soft and a hard delete read calculator_result_loan. As the connecting
-- administrator: on a hardened database finobo_definer owns this function, so finobo_owner's replace fails with 42501.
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
  'Atomically replaces a person''s loan set with links and mortgage detail, soft-deleting the superseded loans. Service-role only.';
