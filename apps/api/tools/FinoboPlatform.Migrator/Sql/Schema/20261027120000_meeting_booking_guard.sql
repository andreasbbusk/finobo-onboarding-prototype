-- The guard (PLAT-683): one attempt in flight per person, and each attempt's meeting end for the overlap check.
-- Truncate, not delete: forced row level security would hide every row from a delete run as the owner. The rows
-- written before this script carry no end, and a person can hold several pending ones.
truncate platform.meeting_booking;

alter table platform.meeting_booking
  -- The requested end once the link's length is known, then the end HubSpot booked.
  add column ends_at timestamptz,
  drop constraint meeting_booking_status_chk,
  -- A pending attempt holds a lease and no outcome, a settled one the reverse, and a booked one has its end.
  add constraint meeting_booking_status_chk check (
    case
      when status = 'pending' then lease_expires_at is not null and resolved_at is null
      when status = 'booked' then lease_expires_at is null and resolved_at is not null and ends_at is not null
      when status in ('rejected', 'failed', 'unknown', 'blocked') then lease_expires_at is null and resolved_at is not null
      else false
    end
  );

-- Not on the time: one advisor holding one meeting per time is HubSpot's to refuse.
create unique index meeting_booking_one_pending_per_person_idx
  on platform.meeting_booking (email_key)
  where status = 'pending';

create index meeting_booking_expires_at_idx
  on platform.meeting_booking (expires_at);

-- The overlap check reads a person's booked and unknown rows by key, which the pending-only index cannot serve.
create index meeting_booking_email_key_idx
  on platform.meeting_booking (email_key);
