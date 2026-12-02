-- Nothing reads or writes these tables: OTP state lives in memory (InMemoryOtpAttemptStore), and neither
-- the service-token purposes nor the household invite have a caller. No used table has a foreign key into
-- them; household_invite's two keys to person go with it.

drop table platform.household_invite;
drop table platform.auth_flow;
drop table platform.service_token;
