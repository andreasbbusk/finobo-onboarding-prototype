-- A booked meeting its consultant cancelled or moved in Outlook, found when the person books over it: it holds no one.
-- It was booked, so it keeps a booked row's columns.
alter table platform.meeting_booking
  drop constraint meeting_booking_status_chk,
  add constraint meeting_booking_status_chk check (
    case
      when status = 'pending' then lease_expires_at is not null and resolved_at is null
      when status in ('booked', 'cancelled') then lease_expires_at is null and resolved_at is not null and ends_at is not null
      when status in ('rejected', 'failed', 'unknown', 'blocked') then lease_expires_at is null and resolved_at is not null
      else false
    end
  );
