-- PLAT-427: platform.person(lower(email)) unique — one person per email address.
--
-- Not in 20260916120000_household_invite.sql: send writes the invited address
-- onto a placeholder, and signup with an invite token has to attach the new
-- login to that placeholder rather than leave a second row with the same
-- address. HouseholdRepository.AttachSignupInviteeAsync (PLAT-427) does that,
-- so the index can land in this slice.
--
-- lower(email) so "Ane@finobo.dk" and "ane@finobo.dk" are the same person.
-- Partial (where email is not null): most placeholder rows — a second adult or
-- a child added without an invite — never get an email at all, and those stay
-- unconstrained.
create unique index person_email_unique_idx
  on platform.person (lower(email))
  where email is not null;

comment on index platform.person_email_unique_idx is
  'One person per lower(email). Partial: a placeholder with no email yet is unconstrained. HouseholdRepository maps a violation on link, patch and invite-send to a 4xx; those are the write paths that can hit it.';
