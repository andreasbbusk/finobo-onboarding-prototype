# AGENTS.md — apps/api/tests/FinoboPlatform.IntegrationTests/Harness

Read the [integration harness](../../../../../docs/api/reference/integration-harness.md)
before changing the database fixture or test roles.

- `HarnessImages` and the root `docker-compose.yml` use the same Postgres tag so the
  integration suite and local development exercise the same version.
- `HarnessStack` creates `harness_admin` without `BYPASSRLS` so the schema runner is tested
  with managed-database privileges.
- `PlatformGrants` restores temporarily revoked grants even when an assertion fails.
  The tests that change grants share a sequential collection.
