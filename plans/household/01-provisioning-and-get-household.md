# PLAT-273 — Provisioning and GET /household

Start at 1. Nothing in this module exists. A leftover migration is a draft you may reuse after a check — it is not done.

**Done when:** after signup, `GET /household` returns one empty adult, no children, `invite: null`.

Creates live on `HouseholdService` (Core). Signup calls that method. Do not hang household writes off `IOnboardingRegistrationStore`.

Provisioning is **not** a Postgres function. The write lives on `HouseholdRepository` (EF Core in a `service_role` scope). The service method and the store method are the same subtask:

|                                                  | Where | Subtask |
| ------------------------------------------------ | ----- | ------- |
| `HouseholdService.CreateHousehold(...)`          | C#    | **3**   |
| `HouseholdRepository.CreateAsync(...)`           | C#    | **3**   |
| Tables, columns, RLS                             | SQL   | **2**   |


GET is **Dashboard**, not Person: one read with nested arrays.


| Copy this                                                                                                                    | Household file                                                |
| ---------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------- |
| `[DashboardRoutes.cs](../../apps/api/src/FinoboPlatform.Api/Modules/Dashboard/DashboardRoutes.cs)`                           | `HouseholdRoutes.cs`                                          |
| `[DashboardEndpoints.cs](../../apps/api/src/FinoboPlatform.Api/Modules/Dashboard/DashboardEndpoints.cs)`                     | `HouseholdEndpoints.cs`                                       |
| `[DashboardModuleStartup.cs](../../apps/api/src/FinoboPlatform.Api/Modules/Dashboard/DashboardModuleStartup.cs)`             | `HouseholdModuleStartup.cs`                                   |
| `[GetDashboardResponse.cs](../../apps/api/src/FinoboPlatform.Api/Modules/Dashboard/Responses/GetDashboardResponse.cs)`       | `GetHouseholdResponse.cs`                                     |
| `[DashboardLoanResponse.cs](../../apps/api/src/FinoboPlatform.Api/Modules/Dashboard/Responses/DashboardLoanResponse.cs)`     | `AdultResponse.cs` / `ChildResponse.cs` / `InviteResponse.cs` |
| `[DashboardService.cs](../../apps/api/src/FinoboPlatform.Core/Modules/Dashboard/DashboardService.cs)`                        | `HouseholdService.cs`                                         |
| `[IDashboardRepository.cs](../../apps/api/src/FinoboPlatform.Core/Modules/Dashboard/Interfaces/IDashboardRepository.cs)`     | `IHouseholdRepository.cs`                                     |
| `[DashboardSnapshot.cs](../../apps/api/src/FinoboPlatform.Core/Modules/Dashboard/DashboardSnapshot.cs)`                      | `HouseholdSnapshot.cs`                                        |
| `[DashboardRepository.cs](../../apps/api/src/FinoboPlatform.Infrastructure/Persistence/Dashboard/DashboardRepository.cs)`    | `HouseholdRepository.cs`                                      |
| `[DashboardEndpointTests.cs](../../apps/api/tests/FinoboPlatform.ContractTests/Modules/Dashboard/DashboardEndpointTests.cs)` | `HouseholdEndpointTests.cs`                                   |
| `[DashboardApiHost.cs](../../apps/api/tests/FinoboPlatform.ContractTests/Support/Hosts/DashboardApiHost.cs)`                 | `HouseholdApiHost.cs`                                         |
| `[Get dashboard.bru](../../apps/api/bruno/Dashboard/Get%20dashboard.bru)`                                                    | `Get household.bru`                                           |


`openapi.json` / `pnpm generate` is frontend's job. Do not make it a stop-when. Run generate only if a test you write actually imports the generated client (these tests hit the host and do not).

Subtask titles below — paste each `##` into Jira under PLAT-273.

## 1. GET /household DTOs + route

Api-laget only. Handler may return empty data. No generate.

**Add**

- `apps/api/src/FinoboPlatform.Api/Modules/Household/HouseholdRoutes.cs` — `/household`, tag `household`, `getHousehold`
- `apps/api/src/FinoboPlatform.Api/Modules/Household/HouseholdEndpoints.cs` — `MapGet`, `RequireAuth` + `RequirePhoneConfirmed`
- `apps/api/src/FinoboPlatform.Api/Modules/Household/Responses/GetHouseholdResponse.cs` — `id`, `adults`, `children`, `invite`
- `apps/api/src/FinoboPlatform.Api/Modules/Household/Responses/AdultResponse.cs`
- `apps/api/src/FinoboPlatform.Api/Modules/Household/Responses/ChildResponse.cs`
- `apps/api/src/FinoboPlatform.Api/Modules/Household/Responses/InviteResponse.cs`

**Edit**

- `apps/api/src/FinoboPlatform.Api/Program.cs` — `app.MapHouseholdEndpoints();` next to `MapDashboardEndpoints`

No `packages/api-contracts/src/household`. Positional records + `[JsonPropertyName]` snake_case, like Dashboard.

**Stop when:** `GET /household` is mapped and returns the DTO shape.

## 2. SQL: household tables, person-links, RLS

No Postgres function here. No backfill.

**Add**

- `apps/api/tools/FinoboPlatform.Migrator/Sql/Schema/<timestamp>_household.sql` — `platform.household`; three link columns on `platform.person` (`household_id`, `is_child`, `is_part_time`) plus the identity columns GET needs; constraints + index; RLS + `current_household_id()`
- `apps/api/docs/modules/household.md` — mermaid of those tables (household UML)

Not `economy` (251). Not `household_invite` (03). Not a `create_household` SQL function.

**Edit after migrate** (do not hand-edit entities)

- Re-scaffold `PlatformDbContext` + `Persistence/Entities/` per `[data-layer.md](../../apps/api/docs/reference/data-layer.md#re-scaffolding-the-dbcontext)`. `ScaffoldDriftTests` fails until this matches.

**Stop when:** `pnpm dev:reset` applies clean; the mermaid matches the tables.

## 3. HouseholdService.CreateHousehold + signup

This subtask owns the write: `HouseholdRepository.CreateAsync` (EF Core, `service_role` scope) and `HouseholdService.CreateHousehold`. There is no Postgres function and no `HouseholdRpc`. Signup is not a new page: `OnboardingService.RegisterAsync` calls `HouseholdService.CreateHousehold(personId, adults: 1, children: 0)` after `personId` exists.

Do **not** add a method on `IOnboardingRegistrationStore`. Do **not** edit `CreateAccountRequest`. Not the invite-signup path.

**Add**

- `apps/api/src/FinoboPlatform.Core/Modules/Household/HouseholdService.cs` — `CreateHousehold`
- `apps/api/src/FinoboPlatform.Core/Modules/Household/Interfaces/IHouseholdRepository.cs` — `CreateAsync`
- `apps/api/src/FinoboPlatform.Infrastructure/Persistence/Households/HouseholdRepository.cs` — `CreateAsync`: lock the person with `FOR UPDATE`, clamp 1–2 adults / 0–10 children, insert household + members, idempotent
- `apps/api/src/FinoboPlatform.Api/Modules/Household/HouseholdModuleStartup.cs` — factory registration like Dashboard (`ValidateOnBuild`)

**Edit**

- `apps/api/src/FinoboPlatform.Core/Modules/Onboarding/OnboardingService.cs` — inject `HouseholdService`; call `CreateHousehold` in `RegisterAsync` after `personId` exists
- `apps/api/src/FinoboPlatform.Api/Modules/Onboarding/OnboardingModuleStartup.cs` — pass `HouseholdService` into the `OnboardingService` factory
- `apps/api/src/FinoboPlatform.Api/Program.cs` — `builder.AddHouseholdModule();`
- `apps/api/src/FinoboPlatform.Infrastructure/Persistence/PlatformPersistenceStartup.cs` — `AddScoped<IHouseholdRepository, HouseholdRepository>()` (no RPC registration)
- Onboarding test hosts that resolve `OnboardingService` — they must also resolve `HouseholdService` (scripted `IHouseholdRepository` is enough)

**Stop when:** create-account leaves one household with one adult in the database.

## 4. Wire GET + tests

`HouseholdService.GetHousehold` + repository read. Same service as create.

**Add**

- `apps/api/src/FinoboPlatform.Core/Modules/Household/HouseholdSnapshot.cs`
- `apps/api/tests/FinoboPlatform.ContractTests/Modules/Household/HouseholdEndpointTests.cs` — every JSON key **present**; 401; 403 without confirmed phone
- `apps/api/tests/FinoboPlatform.ContractTests/Support/Hosts/HouseholdApiHost.cs`
- `apps/api/tests/FinoboPlatform.ContractTests/Support/Doubles/ScriptedHouseholdRepository.cs`
- `apps/api/tests/FinoboPlatform.IntegrationTests/Modules/Household/` — create-account then GET → 1 adult, 0 children, `invite: null`; create twice → one household
- `apps/api/bruno/Household/folder.bru`
- `apps/api/bruno/Household/Get household.bru`

**Edit**

- `IHouseholdRepository.cs` + `HouseholdRepository.cs` — read
- `HouseholdService.cs` — get
- `HouseholdEndpoints.cs` — inject `HouseholdService`, drop the empty stub

**Stop when:** GET returns the provisioned household; `dotnet test` and `dotnet format --verify-no-changes` clean; PR ready for review.