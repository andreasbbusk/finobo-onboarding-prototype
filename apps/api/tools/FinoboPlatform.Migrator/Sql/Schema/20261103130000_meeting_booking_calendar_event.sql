-- Graph's id of the event a booked attempt created in its consultant's calendar, so the meeting can be found there again.
alter table platform.meeting_booking
  add column calendar_event_id text;
