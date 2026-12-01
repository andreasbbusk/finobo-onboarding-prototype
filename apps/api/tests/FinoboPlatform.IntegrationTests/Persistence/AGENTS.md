# AGENTS.md — apps/api/tests/FinoboPlatform.IntegrationTests/Persistence

The carve-out for the RLS matrix files in this folder.

These placements are not free choices. Each is the kind of thing a later reader "tidies up".

- **The four RLS matrix files keep more than one top-level type.** `Persistence/PolicyMatrix.cs`,
  `Persistence/PolicylessTables.cs`, `Persistence/PersonColumnGrants.cs` and
  `Persistence/Rpc/RpcGrantMatrix.cs` each declare their matrix class plus the
  `internal delegate`s that are its column signatures. Away from the table they type, the
  delegates mean nothing. This is the one place the `code-principles-csharp` one-type-per-file rule
  makes the code worse.
