-- One row per booking attempt, which the guard (PLAT-683) reads. Backend-only like platform.auth_flow: no
-- grant or policy for `authenticated`. The hardening phase adds forced RLS and the backend policy.
create table platform.meeting_booking (
  id uuid primary key default gen_random_uuid(),

  -- An HMAC of the email under Meetings--EmailKeySecret, so the table never holds the address.
  email_key text not null,

  starts_at timestamptz not null,
  status text not null,
  lease_expires_at timestamptz,

  -- What HubSpot answered a failed attempt with, never its message, which can echo the request.
  http_status smallint,
  hubspot_category text,
  hubspot_sub_category text,

  hubspot_owner_id text,

  created_at timestamptz not null default now(),
  resolved_at timestamptz,
  expires_at timestamptz not null,

  -- One constraint (D160): a pending attempt holds a lease and no outcome, a settled one the reverse.
  constraint meeting_booking_status_chk check (
    case
      when status = 'pending' then lease_expires_at is not null and resolved_at is null
      when status in ('booked', 'rejected', 'failed', 'unknown') then lease_expires_at is null and resolved_at is not null
      else false
    end
  )
);

comment on table platform.meeting_booking is
  'One row per meeting booking attempt, keyed by a hash of the email. Backend-only: no customer grant.';
