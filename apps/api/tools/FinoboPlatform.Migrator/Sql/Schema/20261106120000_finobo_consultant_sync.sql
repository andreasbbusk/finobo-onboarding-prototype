-- The daily consultant sync fills a row per group member from Graph and HubSpot, and never deletes one, so the two
-- dates a person sets survive it. A row without an owner id waits for the next run's lookup.
alter table platform.finobo_consultant
  add column first_name    text,
  add column last_name     text,
  add column active_from   date, -- the first day they can be booked (Copenhagen date); empty is inactive
  add column inactive_from date, -- the first day they cannot (Copenhagen date); empty is no end
  alter column hubspot_owner_id drop not null,
  drop column refreshed_at,
  add constraint finobo_consultant_dates_in_order check (inactive_from > active_from);

comment on table platform.finobo_consultant is
  'A member of the customer consultant group: mail and names from Graph, HubSpot owner id, and the dates they can be booked between. Backend-only: no customer grant.';
