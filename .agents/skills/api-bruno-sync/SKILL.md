---
name: api-bruno-sync
description: Keep the Bruno collection in `apps/api/bruno/` in step with the API. Use when adding, renaming, removing or reshaping an endpoint, route, schema or guard in `apps/api` or `packages/api-contracts`.
---

# api-bruno-sync

## When to use

- TRIGGER when: editing `apps/api/src/FinoboPlatform.Api/Modules/**/*Endpoints.cs` or its request DTOs; changing a `*_ROUTE` constant or a request/response schema in `packages/api-contracts`; mounting a module in `Program.cs`; changing a route path, `operationId` or guard; `apps/api/openapi.json` changes; the user adds, renames, removes or reshapes an endpoint.
- SKIP: refactors that keep URL, method, headers and bodies identical; test-only changes; generated files; `Modules/Stub/` (see `stub-endpoint`).

Before declaring an endpoint task done:

1. `dotnet build` run from `apps/api`, and the rewritten `apps/api/openapi.json` committed.
2. Endpoint has an explicit `operationId` and tag, a `public` request DTO, and a response covered by the contract tests.
3. A `.bru` request per operation, same method and path, in `apps/api/bruno/<Module>/<Name>.bru` (`BrunoCollectionTests`; stubs excepted).
4. `headers` and the body block fit the request DTO; `body:` matches the block present.
5. `auth: none` for public, `auth: inherit` for authed; any guard beyond the Bearer is named in the `docs` block.
6. Guards run before model binding: 401 precedes 400.
7. No real secrets; new shared variables go in `vars:secret` in `environments/Local.bru`.
8. `dotnet test FinoboPlatform.slnx` passes, run from `apps/api`.

Details, `.bru` syntax and audit commands: [`docs/conventions/api-bruno-sync.md`](../../../docs/conventions/api-bruno-sync.md). Full DSL: [`reference.md`](./reference.md).
