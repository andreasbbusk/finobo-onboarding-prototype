-- PLAT-172: atomic calculator run persist (audit + per-loan projection).
--
-- The API previously wrote calculator_audit and calculator_result_loan as two
-- separate PostgREST statements; a failure between them left an orphaned
-- "latest" audit with zero projection rows, which recall then served as
-- { result: null } forever. This function writes both in one statement so they
-- commit or roll back together.
--
-- Atomicity note: there is deliberately no BEGIN/COMMIT here — a Postgres
-- `function` is forbidden from doing transaction control. The guarantee comes
-- from the call site: `.rpc()` invokes this as a single `select` statement, and
-- Postgres wraps any standalone statement in an implicit transaction. Any raise
-- (including FK 23503 / unique 23505 from the projection insert) rolls back the
-- audit insert too.
--
-- Service-role / admin only: it writes rows for an arbitrary person_id, so it
-- cannot derive identity from auth.uid(). The caller (apps/api calculators
-- service) authorizes ownership via requirePersonId under the RLS client before
-- invoking it.
--
-- p_loan_rows: jsonb array of objects with snake_case keys matching
-- calculator_result_loan columns. An empty array is legal — a zero-loan run
-- persists the audit row only.

create or replace function platform.create_calculator_run(
  p_person_id uuid,
  p_calculator_key text,
  p_input jsonb,
  p_output jsonb,
  p_ai_narrative text,
  p_loan_rows jsonb default '[]'::jsonb
)
  returns uuid
  language plpgsql
  security definer
  set search_path = ''
as $$
declare
  v_audit_id uuid;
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
  if p_loan_rows is null or jsonb_typeof(p_loan_rows) <> 'array' then
    raise exception 'p_loan_rows must be a jsonb array' using errcode = '22023';
  end if;

  insert into platform.calculator_audit (person_id, calculator_key, input, output, ai_narrative)
  values (p_person_id, p_calculator_key, p_input, p_output, p_ai_narrative)
  returning id into v_audit_id;

  insert into platform.calculator_result_loan (
    calculator_run_audit_id,
    loan_id,
    monthly_savings,
    yearly_savings,
    debt_reduction,
    free_equity,
    high_risk_monthly_payment,
    low_risk_monthly_payment
  )
  select
    v_audit_id,
    r.loan_id,
    r.monthly_savings,
    r.yearly_savings,
    r.debt_reduction,
    r.free_equity,
    r.high_risk_monthly_payment,
    r.low_risk_monthly_payment
  from jsonb_to_recordset(p_loan_rows) as r(
    loan_id uuid,
    monthly_savings numeric(14, 2),
    yearly_savings numeric(14, 2),
    debt_reduction numeric(14, 2),
    free_equity numeric(14, 2),
    high_risk_monthly_payment numeric(14, 2),
    low_risk_monthly_payment numeric(14, 2)
  );

  return v_audit_id;
end;
$$;

comment on function platform.create_calculator_run(uuid, text, jsonb, jsonb, text, jsonb) is
  'Atomically persists a calculator run: one calculator_audit row plus its calculator_result_loan projection rows. Returns the audit id. Service-role only.';

-- Postgres grants execute on new functions to PUBLIC by default, and the
-- platform schema is PostgREST-exposed — lock this down to the backend only.
revoke execute on function platform.create_calculator_run(uuid, text, jsonb, jsonb, text, jsonb)
  from public, anon, authenticated;

grant execute on function platform.create_calculator_run(uuid, text, jsonb, jsonb, text, jsonb)
  to service_role;
