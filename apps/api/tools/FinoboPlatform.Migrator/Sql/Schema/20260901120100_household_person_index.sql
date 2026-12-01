-- PLAT-273: covering index for household member reads.
--
-- Plain create index, same as the other schema scripts.

create index person_household_idx
  on platform.person (household_id, is_child, created_at, id);
