-- Rotatable service-to-service bearer secrets, replacing the single static
-- MAGIC_LINK_API_TOKEN env var so tokens can be rotated and revoked without a
-- redeploy. Stored only as SHA-256 hashes; the plaintext is shown once at
-- creation (via the token:* CLI) and never persisted. Access is service_role
-- only (no grants/policies), mirroring platform.onboarding_otp.
create table platform.service_token (
  id uuid primary key default gen_random_uuid(),
  name text not null,                 -- human label, e.g. 'hubspot-prod'
  purpose text not null,              -- which guard may accept it
  token_hash text not null unique,    -- sha256(raw) hex
  created_at timestamptz not null default now(),
  expires_at timestamptz,             -- optional hard expiry
  revoked_at timestamptz,             -- set to revoke; effective on the next request
  last_used_at timestamptz,           -- reserved for best-effort observability
  constraint service_token_purpose_chk check (purpose in ('magic_link', 'hubspot_sync'))
);

-- Guard lookup path: an active (non-revoked) token for a purpose, matched by hash.
create index service_token_lookup_idx
  on platform.service_token (purpose, token_hash)
  where revoked_at is null;

alter table platform.service_token enable row level security;
-- No grant/policy: only service_role (the backend admin client) may read or write.
