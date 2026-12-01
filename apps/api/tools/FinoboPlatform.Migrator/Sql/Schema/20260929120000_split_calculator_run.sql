-- A calculator run is the header a person may read. The audit is the stored
-- input, output and narrative, and the customer role has no privilege on it.
-- A later calculator adds its own result table pointing at calculator_run.
--
-- Earlier scripts created the audit-shaped tables. Nothing is in production, so
-- this script drops them and creates the final shape. There are no rows to copy.

drop table platform.calculator_result_loan;
drop table platform.calculator_audit;

create table platform.calculator_run (
  id uuid primary key default gen_random_uuid(),
  person_id uuid not null references platform.person (id) on delete cascade,
  calculator_key text not null,
  created_at timestamptz not null default now()
);

-- Newest run of one calculator for one person.
create index calculator_run_person_idx
  on platform.calculator_run (person_id, calculator_key, created_at desc);

alter table platform.calculator_run enable row level security;

grant select on table platform.calculator_run to authenticated;

create policy "calculator_run: select own" on platform.calculator_run
  for select to authenticated
  using (
    person_id in (
      select id from platform.person where auth_user_id = (select auth.uid())
    )
  );

comment on table platform.calculator_run is
  'One calculator execution for a person. The signed-in person may read their own rows. The stored input and output live on calculator_audit.';

create table platform.calculator_audit (
  run_id uuid primary key references platform.calculator_run (id) on delete cascade,
  input jsonb not null,
  output jsonb not null,
  ai_narrative text
);

alter table platform.calculator_audit enable row level security;

comment on table platform.calculator_audit is
  'The stored input, output and narrative of one calculator run. No customer grant and no customer policy.';

create table platform.calculator_result_loan (
  id uuid primary key default gen_random_uuid(),
  calculator_run_id uuid not null references platform.calculator_run (id) on delete cascade,
  loan_id uuid not null references platform.loan (id) on delete cascade,
  monthly_savings numeric(14, 2) not null,
  yearly_savings numeric(14, 2) not null,
  debt_reduction numeric(14, 2) not null,
  free_equity numeric(14, 2) not null,
  high_risk_monthly_payment numeric(14, 2) not null,
  low_risk_monthly_payment numeric(14, 2) not null,
  created_at timestamptz not null default now()
);

-- One row per loan within a run, so uniqueness is on the (run, loan) pair.
create unique index calculator_result_loan_uidx
  on platform.calculator_result_loan (calculator_run_id, loan_id);

alter table platform.calculator_result_loan enable row level security;

grant select on table platform.calculator_result_loan to authenticated;

create policy "calculator_result_loan: select own" on platform.calculator_result_loan
  for select to authenticated
  using (
    calculator_run_id in (
      select run.id
        from platform.calculator_run run
       where run.person_id in (
         select id from platform.person where auth_user_id = (select auth.uid())
       )
    )
  );

-- As the connecting administrator: on a hardened database finobo_definer owns this function,
-- and finobo_owner holds that role without inherit, so its replace fails with 42501.
reset role;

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
  if p_loan_rows is null or jsonb_typeof(p_loan_rows) <> 'array' then
    raise exception 'p_loan_rows must be a jsonb array' using errcode = '22023';
  end if;

  insert into platform.calculator_run (person_id, calculator_key)
  values (p_person_id, p_calculator_key)
  returning id into v_run_id;

  insert into platform.calculator_audit (run_id, input, output, ai_narrative)
  values (v_run_id, p_input, p_output, p_ai_narrative);

  insert into platform.calculator_result_loan (
    calculator_run_id,
    loan_id,
    monthly_savings,
    yearly_savings,
    debt_reduction,
    free_equity,
    high_risk_monthly_payment,
    low_risk_monthly_payment
  )
  select
    v_run_id,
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

  return v_run_id;
end;
$$;

comment on function platform.create_calculator_run(uuid, text, jsonb, jsonb, text, jsonb) is
  'Atomically persists a calculator run, its audit archive and its calculator_result_loan rows. Returns the run id. Service-role only.';

revoke execute on function platform.create_calculator_run(uuid, text, jsonb, jsonb, text, jsonb)
  from public, authenticated;

grant execute on function platform.create_calculator_run(uuid, text, jsonb, jsonb, text, jsonb)
  to service_role;
