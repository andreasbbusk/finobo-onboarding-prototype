-- PLAT-17: drop the unused loan.interest_only_end_date column.
--
-- The column was only ever written by the onboarding save-loans path, which set
-- it to the insert timestamp whenever a boolean `interestOnly` flag was true —
-- i.e. it stored "today" as an "end date", which is meaningless. Nothing ever
-- read the column, and the `interestOnly` flag has been removed from the loan
-- input contract, so the column has no remaining producer or consumer.

alter table platform.loan drop column interest_only_end_date;
