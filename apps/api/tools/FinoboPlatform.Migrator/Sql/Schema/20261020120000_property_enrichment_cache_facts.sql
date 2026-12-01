-- PLAT-649: a cache row now carries the provider's facts for the HubSpot upload.
-- A row stored before them would serve no facts for its remaining 180 days. Nothing is in production,
-- and every row is re-derivable from the provider on its next enrichment.
truncate table platform.property_enrichment_cache;
