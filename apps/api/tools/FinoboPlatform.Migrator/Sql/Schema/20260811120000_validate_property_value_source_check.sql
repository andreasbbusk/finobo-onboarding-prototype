-- Validate property_value_source_check added NOT VALID in
-- 20260810140000_rename_enrichment_domain.sql.
--
-- Must run in a separate migration/transaction so the SHARE UPDATE EXCLUSIVE
-- lock from ADD CONSTRAINT is not held across the full validation scan.

alter table platform.property_value
  validate constraint property_value_source_check;
