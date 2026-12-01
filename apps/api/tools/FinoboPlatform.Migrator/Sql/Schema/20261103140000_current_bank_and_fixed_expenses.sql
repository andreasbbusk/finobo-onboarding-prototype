-- The bank and the fixed expenses POST /onboarding/calculate may carry, written when it provisions the household.

-- No foreign key to platform.bank: every refresh deletes and re-inserts its rows.
alter table platform.person
  add column current_bank text;

alter table platform.household
  add column fixed_monthly_expenses numeric(12, 2),
  add constraint household_fixed_monthly_expenses_chk
    check (fixed_monthly_expenses >= 0 and fixed_monthly_expenses <= 1000000);

comment on column platform.person.current_bank is
  'Current bank of the person, as its HubSpot option value. Null where none was given.';
comment on column platform.household.fixed_monthly_expenses is
  'Fixed expenses of the household in kroner a month. Null where none was given.';
comment on constraint household_fixed_monthly_expenses_chk on platform.household is
  'Matches HouseholdFieldRules.MaxFixedMonthlyExpensesDkk (1 000 000).';
