-- PLAT-755: a cache row now carries the loans registered on the property, and only the backend reads the
-- table. Backend-only like platform.meeting_booking: no grant or policy for `authenticated`.
drop policy "property_enrichment_cache: select all" on platform.property_enrichment_cache;

revoke select on table platform.property_enrichment_cache from authenticated;

comment on table platform.property_enrichment_cache is
  'One enrichment per address slug, shared across customers and holding the registered loans. Backend-only: no customer grant.';
