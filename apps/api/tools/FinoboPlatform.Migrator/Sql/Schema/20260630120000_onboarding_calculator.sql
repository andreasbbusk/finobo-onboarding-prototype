-- PLAT-17: onboarding goal and calculator result domain.

create table platform.goal (
  id uuid primary key default gen_random_uuid(),
  person_id uuid not null references platform.person (id) on delete cascade,
  kind text not null,
  target_amount integer,
  horizon_months integer,
  free_text text,
  created_at timestamptz not null default now(),
  deleted_at timestamptz,
  constraint goal_kind_chk check (
    kind in (
      'monthly_savings',
      'debt_reduction',
      'home_renovation',
      'savings_buffer',
      'education',
      'purchase',
      'other'
    )
  )
);

create index goal_person_idx on platform.goal (person_id) where deleted_at is null;

alter table platform.goal enable row level security;

grant select on table platform.goal to authenticated;

create policy "goal: select own" on platform.goal
  for select to authenticated
  using (
    deleted_at is null
    and person_id in (
      select id from platform.person where auth_user_id = (select auth.uid())
    )
  );

create table platform.calculator_audit (
  id uuid primary key default gen_random_uuid(),
  person_id uuid not null references platform.person (id) on delete cascade,
  calculator_key text not null,
  input jsonb not null,
  output jsonb not null,
  ai_narrative text,
  created_at timestamptz not null default now()
);

create index calculator_audit_person_idx
  on platform.calculator_audit (person_id, created_at desc);

alter table platform.calculator_audit enable row level security;

grant select on table platform.calculator_audit to authenticated;

create policy "calculator_audit: select own" on platform.calculator_audit
  for select to authenticated
  using (
    person_id in (
      select id from platform.person where auth_user_id = (select auth.uid())
    )
  );

-- Typed, queryable projection of a calculator run. The raw engine output is
-- kept verbatim in calculator_audit.output (jsonb); this table holds the stable
-- typed subset the app serves. Per-calculator-type detail hangs off this base
-- (calculator_result_loan / calculator_result_property) as it is introduced.
create table platform.calculator_result_loan (
  id uuid primary key default gen_random_uuid(),
  calculator_run_audit_id uuid not null references platform.calculator_audit (id) on delete cascade,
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
  on platform.calculator_result_loan (calculator_run_audit_id, loan_id);

alter table platform.calculator_result_loan enable row level security;

grant select on table platform.calculator_result_loan to authenticated;

create policy "calculator_result_loan: select own" on platform.calculator_result_loan
  for select to authenticated
  using (
    calculator_run_audit_id in (
      select ca.id
        from platform.calculator_audit ca
       where ca.person_id in (
         select id from platform.person where auth_user_id = (select auth.uid())
       )
    )
  );

-- OTP verification state for onboarding (service_role writes only).
create table platform.onboarding_otp (
  id uuid primary key default gen_random_uuid(),
  person_id uuid not null references platform.person (id) on delete cascade,
  phone text not null,
  code_hash text not null,
  expires_at timestamptz not null,
  verified_at timestamptz,
  created_at timestamptz not null default now()
);

create index onboarding_otp_person_idx on platform.onboarding_otp (person_id, created_at desc);

alter table platform.onboarding_otp enable row level security;
