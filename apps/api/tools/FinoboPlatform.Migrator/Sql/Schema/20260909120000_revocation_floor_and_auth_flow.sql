-- ---------------------------------------------------------------------------
-- The revocation floor (D153)
-- ---------------------------------------------------------------------------

-- Null refuses nothing: no session has been revoked.
alter table platform.person
  add column sessions_valid_from timestamptz;

comment on column platform.person.sessions_valid_from is
  'Access tokens issued before this instant are refused. Written by the backend only.';

-- Not in the `authenticated` update grant: a caller could move it backwards and undo a sign-out.

-- ---------------------------------------------------------------------------
-- platform.auth_flow — a code mailed to an address the caller has yet to prove
-- ---------------------------------------------------------------------------

-- Backend-only like platform.service_token: no grant or policy for `authenticated`. The
-- hardening phase adds forced RLS and the backend policy.
create table platform.auth_flow (
  -- Random rather than the person's id, so the handle the browser holds discloses nothing.
  id uuid primary key default gen_random_uuid(),

  -- Closed by a constraint so a new kind is added deliberately, not by a typo.
  kind text not null,

  person_id uuid not null references platform.person (id) on delete cascade,

  -- For an email change, the new address.
  subject text not null,

  -- Never the code itself; the attempt cap and rate limit stop guessing, not the digest.
  secret_hash text not null,

  attempts integer not null default 0,

  expires_at timestamptz not null,
  created_at timestamptz not null default now(),

  constraint auth_flow_kind_chk check (kind in ('email_change')),
  constraint auth_flow_attempts_non_negative_chk check (attempts >= 0)
);

-- Postgres does not index foreign keys, and the cascade and the replace both look up by person.
create index auth_flow_person_idx on platform.auth_flow (person_id, kind);

comment on table platform.auth_flow is
  'One-time codes the backend mailed and has yet to see back. Backend-only: no customer grant.';

-- ---------------------------------------------------------------------------
-- The magic link service-token purpose goes (D137)
-- ---------------------------------------------------------------------------

-- On an already-hardened database forced RLS hides the rows from finobo_owner, so the delete
-- would match nothing and the constraint below would fail. `no force` lifts only the owner's
-- exemption, keeping RLS enabled.
alter table platform.service_token no force row level security;

delete from platform.service_token where purpose = 'magic_link';

alter table platform.service_token force row level security;

alter table platform.service_token
  drop constraint service_token_purpose_chk,
  add constraint service_token_purpose_chk check (purpose in ('hubspot_sync'));
