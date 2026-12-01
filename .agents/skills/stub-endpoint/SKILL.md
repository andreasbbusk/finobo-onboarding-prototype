---
name: stub-endpoint
description: Create, use or replace a temporary stub endpoint in `apps/api` that returns fixed data. Use on `/stub-endpoint`, a request for a stub or fake endpoint, or edits under `Modules/Stub/`.
---

# stub-endpoint: a real endpoint with fixed data

## When to use

- TRIGGER when: the user runs `/stub-endpoint` or `$stub-endpoint`; says "stub an endpoint", "fake endpoint", "mock data", "the API doesn't have this yet", or asks to replace or remove a stub; about to create or edit anything under `Modules/Stub/`.
- SKIP: the endpoint already exists in `apps/api/openapi.json`; test doubles in specs (the `testing` skill); building the real endpoint with real data (normal module work, `apps/api/AGENTS.md`).

Frontend work often needs an endpoint the backend has not built yet. A stub is that endpoint,
built for real in `apps/api`, except that it answers with fixed data. Everything around it is
real from day one: the route, the guard, `openapi.json`, the generated client in
`@finobo/api-contracts`, the web's transport and the API's request and response validation. So
the screen proves the communication works, not just the layout.

When the backend builds the real endpoint, it keeps the stub's operation id and response records.
The generated client and every web call site stay as they are. The stub's folder is deleted.

## Usage

```
/stub-endpoint <what the endpoint returns or does>   create a stub
/stub-endpoint remove <Name>                          replace a stub with the real endpoint
```

In Codex, type `$stub-endpoint` instead of `/stub-endpoint`. Examples:

- `/stub-endpoint list the logged-in customer's loan offers, for the offers page`
- `/stub-endpoint remove GetLoanOffers`

## Rules

1. **One endpoint, one folder.** The stub's code and its README live in
   `apps/api/src/FinoboPlatform.Api/Modules/Stub/<Name>/`. Every file it touches outside that
   folder is listed in the README.
2. **Fixed data only.** The handler returns a static fixture. No service, no database, no
   external call, no state between calls, no calculation, no rate limiting. The real endpoint
   adds those.
3. **Shape it like the real thing.** Use the operation id, guard, tag and record names the real
   endpoint will have. The operation id names the generated client function, so it must not
   change at swap time. The path may.
4. **Mark it.** `.WithSummary("Stub: fixed data until the real endpoint ships")` puts that sentence
   on the generated client function, where the frontend developer sees it.
5. **No real personal data in fixtures.** They are committed. Use made-up names, amounts and IDs
   ("Testbank A"), never a real customer, CPR number or address.
6. **No stub code in `apps/web`.** The web calls the generated client as it does for any endpoint.

## Naming

| Thing | Rule | Example |
| --- | --- | --- |
| Folder and `<Name>` | the operation in PascalCase | `Modules/Stub/GetLoanOffers/` |
| Namespace | follows the folder; anything else fails the build (IDE0130) | `FinoboPlatform.Api.Modules.Stub.GetLoanOffers` |
| Operation id | the operation in camelCase, verb first | `getLoanOffers`, so `getLoanOffers()` in the client |
| Classes | `<Name>Routes`, `<Name>Endpoints` with `Map<Name>Endpoints()` | `GetLoanOffersEndpoints` |
| Records | `<Name>Response` in `Responses/`, `<Name>Request` in `Requests/` | `GetLoanOffersResponse` |
| Tag | the tag of the module the real endpoint will live in | `loans` |

## Layout

```
apps/api/src/FinoboPlatform.Api/Modules/Stub/
├── StubEndpoints.cs               maps every stub, one line each; stays when the last stub goes
└── GetLoanOffers/
    ├── README.md                  what it stands in for, every file outside this folder
    ├── GetLoanOffersRoutes.cs     path, tag, operation id
    ├── GetLoanOffersEndpoints.cs  the mapping and the fixed data
    ├── Responses/                 the response records: the contract the real endpoint keeps
    └── Requests/                  the request record, for a POST, PUT or PATCH only
```

## Create a stub

### 1. Check that a stub is needed

- Search `apps/api/openapi.json` for the operation id. If the real endpoint is there, stop: call
  it from the web the normal way.
- List `Modules/Stub/`. If a stub for this endpoint exists, use it and add your web file to its
  README.

### 2. Collect what is missing

Take what you can from the command text. Ask for the rest in one message:

- What it returns: the fields, with realistic example values.
- Whether it reads (GET) or changes (POST) something, and its input fields.
- Who calls it (the table below).
- Which screen uses it, and the Jira key for the real endpoint if one exists.

| Who calls it | Guard on the mapping | Test credential | Guard row |
| --- | --- | --- | --- |
| a logged-in customer | `.RequireAuth()` | `StubCredential.Session` | `Authenticated` |
| onboarding, after the phone check | `.RequirePhoneVerifiedProof()` | `StubCredential.PhoneVerifiedProof` | `PhoneVerifiedProof` |
| anyone | none | `StubCredential.None` | `none` |

### 3. Write the folder

`GetLoanOffersRoutes.cs`:

```csharp
namespace FinoboPlatform.Api.Modules.Stub.GetLoanOffers;

/// <summary>The stub's path, tag and operation id: the ones the real endpoint will keep.</summary>
internal static class GetLoanOffersRoutes
{
    /// <summary>The caller's loan offers.</summary>
    internal const string Path = "/loans/offers";

    /// <summary>The tag of the module the real endpoint will live in.</summary>
    internal const string Tag = "loans";

    /// <summary>Operation id for <c>GET /loans/offers</c>; the generated client function is named after it.</summary>
    internal const string Operation = "getLoanOffers";
}
```

`GetLoanOffersEndpoints.cs`:

```csharp
using FinoboPlatform.Api.Auth;
using FinoboPlatform.Api.Modules.Stub.GetLoanOffers.Responses;

namespace FinoboPlatform.Api.Modules.Stub.GetLoanOffers;

/// <summary>Stub: fixed data until the real endpoint ships. See <c>README.md</c> in this folder.</summary>
internal static class GetLoanOffersEndpoints
{
    private static readonly GetLoanOffersResponse Fixture = new(
    [
        new LoanOfferResponse("Testbank A", 4.12m, 9850m),
        new LoanOfferResponse("Testbank B", 4.35m, 10120m),
    ]);

    /// <summary>Maps <c>GET /loans/offers</c>.</summary>
    internal static void MapGetLoanOffersEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet(GetLoanOffersRoutes.Path, () => TypedResults.Ok(Fixture))
            .WithName(GetLoanOffersRoutes.Operation)
            .WithTags(GetLoanOffersRoutes.Tag)
            .WithSummary("Stub: fixed data until the real endpoint ships")
            .RequireAuth();
    }
}
```

`Responses/GetLoanOffersResponse.cs` and `Responses/LoanOfferResponse.cs`, one record per file:

```csharp
using System.Text.Json.Serialization;

namespace FinoboPlatform.Api.Modules.Stub.GetLoanOffers.Responses;

/// <summary>The caller's loan offers, cheapest first.</summary>
/// <param name="Offers">One per lender that has answered; empty until one has.</param>
public sealed record GetLoanOffersResponse(
    [property: JsonPropertyName("offers")] IReadOnlyList<LoanOfferResponse> Offers);
```

```csharp
using System.Text.Json.Serialization;

namespace FinoboPlatform.Api.Modules.Stub.GetLoanOffers.Responses;

/// <summary>One lender's offer.</summary>
/// <param name="LenderName">The lender's display name.</param>
/// <param name="InterestRatePercent">The yearly rate in percent, 4.12 meaning 4.12 %.</param>
/// <param name="MonthlyPaymentDkk">The monthly payment in kroner.</param>
public sealed record LoanOfferResponse(
    [property: JsonPropertyName("lenderName")] string LenderName,
    [property: JsonPropertyName("interestRatePercent")] decimal InterestRatePercent,
    [property: JsonPropertyName("monthlyPaymentDkk")] decimal MonthlyPaymentDkk);
```

- **The return type is the contract.** `TypedResults.Ok(...)` publishes the response schema. An
  untyped `Results.Ok` publishes a 200 with no schema, and the generated client gets no type.
- **The guard's `using`.** `FinoboPlatform.Api.Auth` is needed only for `.RequireAuth()` or
  `.RequirePhoneVerifiedProof()`. Drop it on an unguarded stub: an unused `using` fails the build.
- **POST, PUT or PATCH.** Put the body in `Requests/<Name>Request.cs` as a `public sealed class`
  with `[JsonPropertyName]`, `required` properties and DataAnnotations: `[Range]` on a number,
  `[Required]` and `[MaxLength]` on a list. `Modules/Calculators/Requests/RefinancingCalculatorFields.cs`
  is the pattern. Map with `app.MapPost(Routes.Path, (<Name>Request request) => TypedResults.Ok(Fixture))`.
  The API validates the body against those annotations, so a bad request gets a real 400.
- **A required string** takes `[Required(AllowEmptyStrings = true)]` plus `[MinLength(1)]`. A plain
  `[Required]` publishes no `minLength`, so the generated Zod lets `""` through and the API then
  refuses it (`docs/api/reference/schema-emission.md`).
- **A list item** is a `public sealed class` of its own, `<Item>Request` in `Requests/`, one per
  file. The API validates its fields too, and a bad one is reported as `Items[1].Field`.

### 4. Wire it up outside the folder

Each of these is a line outside the folder, and the tests fail without it. List every one in
the README. Nothing else: the Bruno request and the operation counts in the docs come with the
real endpoint.

1. `Modules/Stub/StubEndpoints.cs`: add `app.Map<Name>Endpoints();` and its `using`.
2. `apps/api/tests/FinoboPlatform.ContractTests/OpenApi/ResponseContractTests.Stubs.cs`: add a row
   to `StubEndpoints`, such as `("getLoanOffers", "GET", "/loans/offers", null, StubCredential.Session)`.
   For a body, pass it as a JSON string. The test calls the stub with that credential and checks
   the answer against the published schema.
3. `apps/api/tests/FinoboPlatform.ContractTests/Auth/AuthGuardContractTests.cs`: add
   `"getLoanOffers -> Authenticated"` under the `// Stubs` comment.
4. `packages/api-contracts/scripts/emit-route-constants.test.ts` and
   `openapi-breaking-change.test.ts`. Both list every operation in `openapi.json`, so `pnpm test`
   fails without the stub. Add `{ name: 'GET_LOAN_OFFERS_ROUTE', path: '/loans/offers' }` to the
   first and `{ kind: 'operation-removed', operation: 'GET /loans/offers', detail: removed }` to
   the second, each in sorted order (by `name`, and by `METHOD path`).

### 5. Build, regenerate, test

From `apps/api`:

```bash
dotnet build FinoboPlatform.slnx             # also rewrites apps/api/openapi.json
dotnet tests/FinoboPlatform.ContractTests/bin/Debug/net10.0/FinoboPlatform.ContractTests.dll \
  -class '*ResponseContractTests' -class '*AuthGuardContractTests' -class '*OpenApiDocumentTests'
dotnet format FinoboPlatform.slnx --verify-no-changes
```

`dotnet test --filter` runs zero tests in this solution, which is why the test dll is run
directly. Then, from the repo root:

```bash
pnpm --filter @finobo/api-contracts generate   # rewrites packages/api-contracts/generated/
pnpm --filter @finobo/api-contracts test       # the two operation lists from step 4.4
```

Commit `apps/api/openapi.json` and `packages/api-contracts/generated/` with the stub. CI fails the
`api-test` and `contracts-check` jobs if either is stale, and `workspace-check` if a list from
step 4.4 is missing the operation.

### 6. Use it from the web

Call the generated function from a server function in `features/<feature>/<feature>.functions.ts`,
as for any endpoint (see "Server function rules" in `apps/web/src/features/AGENTS.md`):

```ts
import { getLoanOffers as fetchLoanOffers } from '@finobo/api-contracts/generated/client'
import { createServerFn } from '@tanstack/react-start'

import { verifySession } from '~/lib/auth/verify-session'

export const getLoanOffers = createServerFn({ method: 'GET' }).handler(async () => {
  await verifySession()
  return fetchLoanOffers()
})
```

Add each web file that calls the operation to the README's "Used in" table, and check it with
`grep -rln "<operationId>" apps/web/src`. To click through locally, run the API
(`dotnet run --project src/FinoboPlatform.Api` from `apps/api`) and `pnpm dev:web`.

### The README

`Modules/Stub/GetLoanOffers/README.md`, filled in:

```markdown
# Stub: getLoanOffers

Temporary. `GET /loans/offers` answers with fixed data until the real endpoint ships. Replace it
with `/stub-endpoint remove GetLoanOffers` (`$stub-endpoint` in Codex).

**Real endpoint:** PLAT-123 (or: not filed yet)

## Requested endpoint

- **What it does:** lists the logged-in customer's loan offers, cheapest first
- **Who calls it:** a logged-in customer (`.RequireAuth()`)
- **Response:** `Responses/GetLoanOffersResponse.cs`
- **Notes:** an empty `offers` list means no lender has answered yet

## Outside this folder

| File | What the stub added | When the real endpoint ships |
| --- | --- | --- |
| `Modules/Stub/StubEndpoints.cs` | `app.MapGetLoanOffersEndpoints();` | remove |
| `tests/…/OpenApi/ResponseContractTests.Stubs.cs` | the `getLoanOffers` row | move to the real module's case list |
| `tests/…/Auth/AuthGuardContractTests.cs` | `"getLoanOffers -> Authenticated"` | keep |
| `packages/api-contracts/scripts/emit-route-constants.test.ts` | `GET_LOAN_OFFERS_ROUTE` | keep; change the path if it moves |
| `packages/api-contracts/scripts/openapi-breaking-change.test.ts` | `GET /loans/offers` | keep; change the path if it moves |
| `apps/api/openapi.json`, `packages/api-contracts/generated/` | regenerated | keep; regenerate |

## Used in

| File | Uses |
| --- | --- |
| `apps/web/src/features/loans/loans.functions.ts` | `getLoanOffers()` from the generated client |
```

## Replace a stub with the real endpoint

`/stub-endpoint remove <Name>`. This is backend work, done in the PR that builds the real
endpoint. The README's "Outside this folder" table says what happens to each file.

1. Build the real endpoint in its module, `Modules/<Module>/`, the normal way
   (`apps/api/AGENTS.md`), with its Bruno request (`api-bruno-sync`) and the operation counts.
   Move the stub's `Responses/` and `Requests/` records there and keep the operation id. Change
   only each record's namespace, to follow its new folder (IDE0130 fails the build otherwise).
   The schema name is the type name alone, so the contract does not change.
2. Delete `Modules/Stub/<Name>/` and its line in `StubEndpoints.cs`.
3. Move the row from `ResponseContractTests.Stubs.cs` to the real module's case list, on that
   module's test host. Keep the guard row unless the guard changed.
4. Rebuild, then regenerate. When the contract is kept, `apps/api/openapi.json` and the
   generated client lose only the stub summary line. The web does not change. If the path
   moved, change it in the two `packages/api-contracts/scripts/` lists too.
5. If the real response has to differ from the stub's, the files in "Used in" are where the
   web needs fixing. `pnpm turbo typecheck --filter=@finobo/web` names them.
6. Run `dotnet test FinoboPlatform.slnx` from `apps/api` and
   `pnpm --filter @finobo/api-contracts test` from the root.

## Pre-finalize checklist

- [ ] The operation is not already in `apps/api/openapi.json` (when creating).
- [ ] Everything for the stub is in `Modules/Stub/<Name>/`, named per the table.
- [ ] The handler returns a fixture: no service, database, external call, state or calculation.
- [ ] Operation id, guard, tag and record names match the planned real endpoint.
- [ ] `.WithSummary("Stub: fixed data until the real endpoint ships")` is on the mapping.
- [ ] Fixtures hold made-up data only.
- [ ] Contract-test row, guard row and the two `packages/api-contracts/scripts/` lists are
      added and listed in the README. No Bruno request, no count changes.
- [ ] A required string in a request has `[Required(AllowEmptyStrings = true)]` and `[MinLength(1)]`.
- [ ] `dotnet build`, the contract tests, `dotnet format --verify-no-changes` and
      `pnpm --filter @finobo/api-contracts test` pass.
- [ ] `openapi.json` and `packages/api-contracts/generated/` are regenerated and committed.
- [ ] The README's "Used in" matches `grep -rln "<operationId>" apps/web/src`.
