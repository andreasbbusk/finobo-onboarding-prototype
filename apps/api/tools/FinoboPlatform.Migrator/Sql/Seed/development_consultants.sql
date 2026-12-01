-- The stub scheduler's two consultants, complete and started, so a local API offers times; fake owner ids, since a stub
-- booking writes no owner. A file of its own, because the runner never reapplies a seed script it has already run.
insert into platform.finobo_consultant (id, email, first_name, last_name, hubspot_owner_id, active_from)
values
  ('6f1c2a4e-8b3d-4c5a-9e7f-1a2b3c4d5e01', 'dennis@example.invalid', 'Dennis', 'Stub', '1', '2026-01-01'),
  ('6f1c2a4e-8b3d-4c5a-9e7f-1a2b3c4d5e02', 'louise@example.invalid', 'Louise', 'Stub', '2', '2026-01-01')
on conflict (id) do nothing;
