-- A precomputed sha256 of the well-known local bearer, so seeding needs no extension. Must
-- never reach an environment that serves anybody.

insert into platform.service_token (name, purpose, token_hash)
values (
  'local-dev',
  'hubspot_sync',
  'a954fc0f2f00bb3a8a29a4556649ac783d8f79c67c421e4b6b75975d2f715c22'
)
on conflict do nothing;
