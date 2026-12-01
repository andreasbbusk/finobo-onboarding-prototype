-- PLAT-738: platform.person.claim_expires_at — until when a pre-account case may be claimed.
--
-- POST /onboarding/calculate stores its case on a person with no login and no contact, and sets this to
-- the expiry of the phone proof it was called with, so the case id it answers stops working within the hour.

alter table platform.person
  add column claim_expires_at timestamptz;

comment on column platform.person.claim_expires_at is
  'Until when the pre-account case on this row may be claimed: the expiry of the phone proof it was stored under. Null on every other row.';
