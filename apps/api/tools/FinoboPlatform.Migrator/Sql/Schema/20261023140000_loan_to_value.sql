-- A run stores the loan-to-value it showed.
-- The column is not null and nothing is in production, so the runs stored without it go rather than convert.

-- Truncate, not delete: forced row level security would hide every row from a delete run as the owner.
truncate platform.calculator_run cascade;

-- Unbounded: a 0.01 kr value under 9,999,999,999 kr of debt would overflow a fixed precision and leave the run unstored.
alter table platform.calculator_result_refinancing
  add column loan_to_value numeric not null;

comment on column platform.calculator_result_refinancing.loan_to_value is
  'The loan-to-value the run showed: a fraction rounded to 4 decimals, not kroner, in an unbounded numeric since it is never capped.';

-- Dropped rather than replaced: finobo_definer owns it on a hardened database, so finobo_owner's replace fails
-- with 42501, while owning the schema lets it drop it.
drop function platform.create_calculator_run(uuid, text, jsonb, jsonb, jsonb);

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
    new_monthly_payment,
    monthly_savings,
    yearly_savings,
    debt_reduction,
    free_equity,
    loan_to_value
  )
  select
    v_run_id,
    r.rules_version,
    r.current_monthly_payment,
    r.new_monthly_payment,
    r.monthly_savings,
    r.yearly_savings,
    r.debt_reduction,
    r.free_equity,
    r.loan_to_value
  from jsonb_to_record(p_refinancing) as r(
    rules_version text,
    current_monthly_payment numeric,
    new_monthly_payment numeric,
    monthly_savings numeric,
    yearly_savings numeric,
    debt_reduction numeric,
    free_equity numeric,
    loan_to_value numeric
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
