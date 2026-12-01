-- The customer consultant a reservation chose, by Entra object id; a pending, booked or unknown row holds them at its
-- time. No unique index on the consultant and the time: the reservation's advisory lock alone prevents a double booking.
alter table platform.meeting_booking
  add column consultant_id uuid;
