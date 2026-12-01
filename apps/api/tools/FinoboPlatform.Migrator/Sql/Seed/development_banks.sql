-- The bank list GET /onboarding/banks serves. Finobo copies it daily from a HubSpot property; the prototype has no
-- HubSpot, so the refresh fails and these rows are served instead. The value is the bank's CVR where the seeded homes'
-- loans point at it, so /address/enrich can suggest the bank; elsewhere it is the name, which suggests nothing.
insert into platform.bank (name, hubspot_value, updated_at)
values
  ('Arbejdernes Landsbank', 'Arbejdernes Landsbank', now()),
  ('Danske Bank', '61126228', now()),
  ('Jyske Bank', '17616617', now()),
  ('Lån & Spar Bank', 'Lån & Spar Bank', now()),
  ('Nordea', '25992180', now()),
  ('Nykredit Bank', 'Nykredit Bank', now()),
  ('Ringkjøbing Landbobank', 'Ringkjøbing Landbobank', now()),
  ('Spar Nord', 'Spar Nord', now()),
  ('Sparekassen Kronjylland', 'Sparekassen Kronjylland', now()),
  ('Sydbank', 'Sydbank', now()),
  ('Vestjysk Bank', 'Vestjysk Bank', now()),
  ('Anden bank', 'Anden bank', now())
on conflict (name) do nothing;
