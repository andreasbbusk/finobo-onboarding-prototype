-- Vendor-neutral enrichment naming: Resights-specific identifiers → enrichment*.
--
-- Deploy note (PR #139): this migration ships in the same release as the
-- apps/api consumer rename (address.repository → property_enrichment_cache).
-- apps/api is the only Supabase client for this table; apply migration and
-- deploy the API together — no rolling-compat shim for resights_cache.

alter table platform.resights_cache rename to property_enrichment_cache;

alter policy "resights_cache: select all" on platform.property_enrichment_cache
  rename to "property_enrichment_cache: select all";

-- Keep legacy `resights` rows unchanged; new enrichments use `raadtilbolig`.
-- Add as NOT VALID so new writes are checked immediately without a full-table
-- scan in this transaction. Validate in a later migration (separate txn).
alter table platform.property_value
  drop constraint property_value_source_check;

alter table platform.property_value
  add constraint property_value_source_check check (
    source in ('user_input', 'bbr', 'resights', 'raadtilbolig', 'bank_appraisal')
  ) not valid;
