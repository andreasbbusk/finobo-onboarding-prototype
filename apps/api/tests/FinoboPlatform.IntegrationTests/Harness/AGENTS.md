# AGENTS.md — apps/api/tests/FinoboPlatform.IntegrationTests/Harness

The integration harness: the one placement rule that pins this folder, the measured facts its comments hold, and the reference page to read before a test needs a database.

## The carve-outs

These placements are not free choices. Each is the kind of thing a later reader "tidies up".


- **`tests/FinoboPlatform.IntegrationTests/Harness/` is never renamed or moved.**
  [`mirror-test-images.yml`](../../../../../.github/workflows/mirror-test-images.yml) names
  `Harness/HarnessImages.cs` twice, and its `paths:` trigger would not error on a rename. It
  would stop firing, and a later tag bump would surface days afterwards as a `not found` in the
  unrelated `api-test` job.

## Measured facts in the harness are evidence, not prose

`IntegrationTests/Harness/` raises real containers, applies the schema with the runner from
empty, and hands `finobo_app` the grants a test needs before it can see a row. What those
comments hold is measurement:

- a pinned image tag **with its reason**: `HarnessImages` pins `postgres:17.11`, and
  `.devcontainer/docker-compose.yml` pins the same one, so a developer and the suite measure the
  same server. A bump moves both, and the mirror workflow with them;
- an attribute set **with its reason**: `HarnessStack` creates `harness_admin` without
  `BYPASSRLS`, because that is what an Azure administrator receives, so a role model only a
  superuser could apply fails here rather than in a deployment;
- which grant a role needs, and when it comes back: `PlatformGrants` restores a revoked grant in
  a `finally`, issues both statements on `CancellationToken.None`, and is safe only while the
  collection runs sequentially.

**The failure this prevents:** none of these fails a build when it is trimmed. It fails the next
run, opaquely, and costs the debugging session that produced the number in the first place.
Shorten the sentence if you must, but keep the number and its reason.

## Deep reference

| Area | Read it before | What it covers |
| ---- | -------------- | -------------- |
| [The integration harness](../../../../../docs/api/reference/integration-harness.md) | writing a test that needs a database | the container and what it does and does not prove |
