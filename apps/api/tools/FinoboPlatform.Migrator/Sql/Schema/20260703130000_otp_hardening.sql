-- Hardens onboarding OTP against brute force and enforces phone verification
-- server-side before a full lead is submitted.

-- Per-code verify attempt counter, so the service can lock a code after too
-- many wrong guesses instead of allowing unlimited attempts within the TTL.
alter table platform.onboarding_otp
  add column attempts integer not null default 0;

-- Server-side proof that the person completed SMS verification for their current
-- phone. Set true on a successful OTP verify; reset to false whenever the contact
-- phone changes so the flag always reflects the number currently on file.
alter table platform.person
  add column phone_verified boolean not null default false;
