-- Replaced whole by each refresh from beregner_voksen_1_nuvaerende_bank. Backend-only like platform.service_token: no
-- grant or policy for `authenticated`. The hardening phase adds forced RLS and the backend policy.
create table platform.bank (
  -- The option's label, which the customer picks.
  name text primary key,

  -- The option's value: HubSpot refuses a write that sends the label, and the two can differ.
  hubspot_value text not null,

  updated_at timestamptz not null
);

comment on table platform.bank is
  'The banks offered in onboarding, copied from a HubSpot property''s visible options. Backend-only: no customer grant.';
