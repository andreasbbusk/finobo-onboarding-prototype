-- PLAT-382: one cache row per address.
--
-- platform.property_enrichment_cache carried nothing but its primary key on id --
-- still named resights_cache_pkey, from before 20260810140000 renamed the table --
-- and no index on address at all. EnrichmentCacheRepository inserted on every cache
-- miss, so a second store for an address appended a row rather than replacing one:
-- the table grew without bound and nothing swept it. The lookup had no `order by`
-- either, so once an address held several live rows, which blob won was arbitrary
-- and a stale-but-unexpired one could beat a fresher one.
--
-- This constraint is what turns the repository's write into
-- `insert ... on conflict (address) do update`, and what leaves a lookup no rows to
-- choose between.

-- The table is a six-month cache in front of the Raadtilbolig provider and nothing is
-- in production, so the duplicates standing in the way of the constraint are dropped
-- wholesale rather than merged: every row is re-derivable from the provider on the
-- next uncached call, which is the same path an expired row already takes.
truncate table platform.property_enrichment_cache;

alter table platform.property_enrichment_cache
  add constraint property_enrichment_cache_address_key unique (address);
