-- The daily consultant sync stores each member's Graph photo, so a booking answers it without calling Graph.
alter table platform.finobo_consultant
  add column photo text; -- a data URI of Graph's 96x96 photo; empty where the consultant has none

comment on table platform.finobo_consultant is
  'A member of the customer consultant group: mail, names and photo from Graph, HubSpot owner id, and the dates they can be booked between. Backend-only: no customer grant.';
