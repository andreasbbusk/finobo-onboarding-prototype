-- Only the HubSpot scheduler wrote these (PLAT-784). http_status stays: the Graph scheduler's refusals fit it too.
alter table platform.meeting_booking
  drop column hubspot_category,
  drop column hubspot_sub_category,
  drop column hubspot_owner_id;
