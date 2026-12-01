-- property_value.source says where a value came from: the provider's rung or the customer.
-- raadtilbolig named the provider instead, and nothing writes bbr, resights or bank_appraisal.
--
-- Nothing is in production, so rows outside the new set are deleted rather than mapped: none of
-- them records which rung its value came from.

-- Forced row level security hides every row from the owner, so it is lifted for the delete alone;
-- the hardening phase forces it again on every run as well.
alter table platform.property_value no force row level security;

delete from platform.property_value
 where source not in ('avm', 'last_sale', 'public_valuation', 'user_input');

alter table platform.property_value force row level security;

alter table platform.property_value
  drop constraint property_value_source_check;

alter table platform.property_value
  add constraint property_value_source_check check (
    source in ('avm', 'last_sale', 'public_valuation', 'user_input')
  );
