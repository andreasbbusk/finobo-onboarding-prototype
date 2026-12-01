-- Only consultants HubSpot has as an owner get a row, so one who is not is asked about again on every meeting.
-- Backend-only like platform.meeting_booking: no grant for `authenticated`, and the hardening phase adds its RLS.
create table platform.finobo_consultant (
  id               uuid primary key,
  email            text not null,
  hubspot_owner_id text not null,
  refreshed_at     timestamptz not null -- when HubSpot was last asked
);

comment on table platform.finobo_consultant is
  'A customer consultant and their HubSpot owner id, as last looked up. Backend-only: no customer grant.';
