-- Validates the constraint 20261008120000 added NOT VALID, in its own transaction, so the scan
-- holds only a SHARE UPDATE EXCLUSIVE lock.

alter table platform.auth_flow
  validate constraint auth_flow_kind_credential_chk;
