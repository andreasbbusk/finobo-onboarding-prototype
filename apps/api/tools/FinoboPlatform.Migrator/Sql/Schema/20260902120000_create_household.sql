-- PLAT-273: validate the person constraints added NOT VALID in
-- 20260901120000_household.sql. This lives here rather than a migration of
-- its own: it only needs a later transaction than ADD CONSTRAINT, and this
-- file is already that. The index is in place from
-- 20260901120100_household_person_index.sql so the scan can use it.
--
-- Household provisioning is EF Core in HouseholdRepository, not a
-- SECURITY DEFINER function — a person lock, one household insert and the
-- member rows are one SaveChanges in a service_role scope.

alter table platform.person
  validate constraint person_household_id_fkey;

alter table platform.person
  validate constraint person_is_part_time_child_only_chk;

alter table platform.person
  validate constraint person_household_link_chk;
