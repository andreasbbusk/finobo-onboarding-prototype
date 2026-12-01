-- The days the meeting link offers no time on, read on every free-times read and every booking. Backend-only like
-- platform.meeting_booking: no grant or policy for `authenticated`. The hardening phase adds forced RLS and the backend policy.
create table platform.meeting_closed_day (
  day        date primary key,   -- closed the whole day (Copenhagen date)
  name       text not null,      -- e.g. 'Langfredag', 'Juleferie'
  created_at timestamptz not null default now()
);

comment on table platform.meeting_closed_day is
  'A Copenhagen date the meeting link offers no time on. Backend-only: no customer grant, and the API only reads it.';

-- The schema's default privileges give service_role every privilege; the API has nothing that writes a row yet.
revoke all on platform.meeting_closed_day from service_role;
grant select on platform.meeting_closed_day to service_role;

-- Literal rows, never computed: an admin edits the table. Grundlovsdag stays open, but in 2028 it is 2. pinsedag.
insert into platform.meeting_closed_day (day, name) values
  ('2026-04-02', 'Skærtorsdag'),
  ('2026-04-03', 'Langfredag'),
  ('2026-04-06', '2. påskedag'),
  ('2026-05-14', 'Kristi himmelfartsdag'),
  ('2026-05-25', '2. pinsedag'),
  ('2026-12-24', 'Juleaftensdag'),
  ('2026-12-25', '1. juledag'),
  ('2026-12-26', '2. juledag'),
  ('2026-12-27', 'Juleferie'),
  ('2026-12-28', 'Juleferie'),
  ('2026-12-29', 'Juleferie'),
  ('2026-12-30', 'Juleferie'),
  ('2026-12-31', 'Nytårsaftensdag'),
  ('2027-01-01', 'Nytårsdag'),
  ('2027-03-25', 'Skærtorsdag'),
  ('2027-03-26', 'Langfredag'),
  ('2027-03-29', '2. påskedag'),
  ('2027-05-06', 'Kristi himmelfartsdag'),
  ('2027-05-17', '2. pinsedag'),
  ('2027-12-24', 'Juleaftensdag'),
  ('2027-12-25', '1. juledag'),
  ('2027-12-26', '2. juledag'),
  ('2027-12-27', 'Juleferie'),
  ('2027-12-28', 'Juleferie'),
  ('2027-12-29', 'Juleferie'),
  ('2027-12-30', 'Juleferie'),
  ('2027-12-31', 'Nytårsaftensdag'),
  ('2028-01-01', 'Nytårsdag'),
  ('2028-04-13', 'Skærtorsdag'),
  ('2028-04-14', 'Langfredag'),
  ('2028-04-17', '2. påskedag'),
  ('2028-05-25', 'Kristi himmelfartsdag'),
  ('2028-06-05', '2. pinsedag'),
  ('2028-12-24', 'Juleaftensdag'),
  ('2028-12-25', '1. juledag'),
  ('2028-12-26', '2. juledag'),
  ('2028-12-27', 'Juleferie'),
  ('2028-12-28', 'Juleferie'),
  ('2028-12-29', 'Juleferie'),
  ('2028-12-30', 'Juleferie'),
  ('2028-12-31', 'Nytårsaftensdag'),
  ('2029-01-01', 'Nytårsdag'),
  ('2029-03-29', 'Skærtorsdag'),
  ('2029-03-30', 'Langfredag'),
  ('2029-04-02', '2. påskedag'),
  ('2029-05-10', 'Kristi himmelfartsdag'),
  ('2029-05-21', '2. pinsedag'),
  ('2029-12-24', 'Juleaftensdag'),
  ('2029-12-25', '1. juledag'),
  ('2029-12-26', '2. juledag'),
  ('2029-12-27', 'Juleferie'),
  ('2029-12-28', 'Juleferie'),
  ('2029-12-29', 'Juleferie'),
  ('2029-12-30', 'Juleferie'),
  ('2029-12-31', 'Nytårsaftensdag'),
  ('2030-01-01', 'Nytårsdag'),
  ('2030-04-18', 'Skærtorsdag'),
  ('2030-04-19', 'Langfredag'),
  ('2030-04-22', '2. påskedag'),
  ('2030-05-30', 'Kristi himmelfartsdag'),
  ('2030-06-10', '2. pinsedag'),
  ('2030-12-24', 'Juleaftensdag'),
  ('2030-12-25', '1. juledag'),
  ('2030-12-26', '2. juledag'),
  ('2030-12-27', 'Juleferie'),
  ('2030-12-28', 'Juleferie'),
  ('2030-12-29', 'Juleferie'),
  ('2030-12-30', 'Juleferie'),
  ('2030-12-31', 'Nytårsaftensdag'),
  ('2031-01-01', 'Nytårsdag');
