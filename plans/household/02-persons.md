# PLAT-251 — Persons (adults and children)

Depends on PLAT-273. PLAT-252 is the same work — do not run it as a second story.

One resource: **person**. Adults and children are the same table (`platform.person`) with a discriminator (`is_child`). That pattern is **single-table inheritance** (STI), in EF Core **table-per-hierarchy (TPH)**. There is no `adults` table and no `children` table. GET still *projects* members into `adults[]` and `children[]` because the household view and the calculator need that split — writes do not.

**Household owns membership. Person owns identity. Economy holds income** — append-only rows per adult, linked by `person_id`. GET takes the latest as current (never null: first row is **0** / **0**). Children never get a row.


| Module    | HTTP                     | What it is                                                           |
| --------- | ------------------------ | -------------------------------------------------------------------- |
| Household | `GET /household`         | already shipped — nested read; this story fills income from economy  |
| Household | `POST /household/link`   | add a person to this household (insert + set the three link columns) |
| Household | `POST /household/unlink` | remove membership                                                    |
| Person    | `PATCH /person/{id}`                 | partial save of identity / employment, and income on an adult |
| Person    | `GET /person/{id}/economy`           | current income pair                                           |
| Person    | `GET /person/{id}/economy/history`   | recorded income figures, oldest first; last element is current |


This story **creates** `platform.economy`. Income is not columns on `person`. An adult is linked by `economy.person_id` → `person.id`. Every adult **has at least one** row from provision or link — insert `0` / `0` (or the figures in the link body). Current is the latest row: `gross_income_monthly` / `net_income_monthly` as numbers (never `null`) — nested on GET household **and** `GET /person/{id}/economy`. History is `GET /person/{id}/economy/history`: `gross_income_history` and `net_income_history` — every recorded figure, oldest first; the last element **is** current. A graph reads only the histories. No `previous_*` columns.

A different gross or net within `PersonFieldRules.IncomeCorrectionWindow` (5 days) rewrites the amounts on the latest row and leaves `created_at`. After that, a change inserts a new row. Old rows stay. Same current values are a no-op. JSON `null` on income is 4xx — send `0` to zero. A child must never have an economy row (SQL trigger).

**Done when:** a household can link a second adult and up to ten children, patch any member's identity (and an adult's income), and unlink a **placeholder** (no login). GET household and `GET /person/{id}/economy` return current income as numbers (0 when never set). `GET /person/{id}/economy/history` returns `gross_income_history` / `net_income_history` that include current as the last element. Changing income rewrites the latest row inside the window and appends after it; earlier figures stay. A logged-in adult is **not** unlinked here — that is leave, in 400, which this story does not implement. Unlink of a logged-in adult is 4xx. Create-account `adults` (1–2) and `children` (0–10) insert that many empty person rows via the existing `CreateHousehold`; a later `POST /link` is then 409 if the cap is already full.

Do not implement invite. Do not edit plan 03.

**Counts are rows, not integers.** Household has no `adult_count` / `children_count`. After signup, the only record of how many people live there is `adults[].Length` / `children[].Length` on GET. Link inserts a row; unlink deletes one. Do not increment or decrement an int anywhere.

The leftover `int adults` / `int children` in 273 are **signup input only** — “insert this many empty person rows”, then they are gone. 273 hardcodes `1, 0`. This story wires them from create-account (omit → 1 and 0) and replaces the private `MinAdults` / `MaxAdults` / `MinChildren` / `MaxChildren` on `HouseholdRepository` with `MAX_HOUSEHOLD_ADULTS` / `MAX_CHILDREN`. Do not edit plan 1. Do not call `CreateHousehold` again to grow the household — it is idempotent.

Call sites this story must stop treating as a stored count:


| File                                                                 | Today                                                                     | 251                                                                   |
| -------------------------------------------------------------------- | ------------------------------------------------------------------------- | --------------------------------------------------------------------- |
| `OnboardingService.RegisterAsync`                                    | `adults: 1, children: 0` plus a comment that more members come via invite | pass create-account; comment that later members come via `POST /link` |
| `CreateAccountRequest` / `create-account.ts` / `AccountRegistration` | no fields                                                                 | optional `adults` 1–2, `children` 0–10                                |
| `HouseholdRepository`                                                | private `MinAdults` 1, `MaxAdults` 2, `MinChildren` 0, `MaxChildren` 10   | the named constants                                                   |
| `apps/api/docs/modules/household.md`                                 | “exactly one household and one adult”                                     | default signup is 1 / 0; create-account can insert more placeholders  |
| Tests that assume default signup                                     | 1 adult, 0 children                                                       | keep that for omit; add `adults: 2, children: 2`                      |


`CreateAsync(personId, int adults, int children)` **keeps** those parameters — they are how many placeholders to insert, not a household column. HubSpot `antal_voksne` is out of scope (PLAT-385).

Writes copy **Person** (`UpdatePersonRequest` trim-in-setter, omitted key = skip, JSON `null` = clear). Store writes copy `HouseholdRepository.CreateAsync` (EF Core in a `service_role` scope — do not add `HouseholdRpc`). After link, unlink and person patch, return `GetHouseholdResponse` via the existing GET snapshot. `id` stays on each member on GET (273) — the client uses it for PATCH and unlink.

Do **not** keep the children replace-by-id body (full set, omitted id = delete). That was PUT. Every member is now one person: link / patch / unlink.


| Copy this                                                                                                                                      | New file                                                                              |
| ---------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------- |
| `[UpdatePersonRequest.cs](../../apps/api/src/FinoboPlatform.Api/Modules/Person/Requests/UpdatePersonRequest.cs)`                               | `LinkPersonRequest.cs` / `UnlinkPersonRequest.cs` / `UpdateHouseholdPersonRequest.cs` |
| `[SendOtpRequest.cs](../../apps/api/src/FinoboPlatform.Api/Modules/Otp/Requests/SendOtpRequest.cs)` `DanishPhone.E164Pattern`                  | phone on the person patch                                                             |
| `[PersonRoutes.cs](../../apps/api/src/FinoboPlatform.Api/Modules/Person/PersonRoutes.cs)` extra constants                                      | extra constant on `PersonRoutes.cs` **and** `HouseholdRoutes.cs`                      |
| `[PersonEndpoints.cs](../../apps/api/src/FinoboPlatform.Api/Modules/Person/PersonEndpoints.cs)` extra `MapPatch`                               | `MapPatch` on Person; `MapPost` link/unlink on Household                              |
| `[PersonRequestValidationTests.cs](../../apps/api/tests/FinoboPlatform.ContractTests/Modules/Person/PersonRequestValidationTests.cs)`          | `HouseholdPersonRequestValidationTests.cs`                                            |
| `[HouseholdRepository.cs](../../apps/api/src/FinoboPlatform.Infrastructure/Persistence/Households/HouseholdRepository.cs)`                     | extra write methods on that file (EF, not an RPC)                                     |
| `[DashboardRepository.cs](../../apps/api/src/FinoboPlatform.Infrastructure/Persistence/Dashboard/DashboardRepository.cs)` `decimal` → `double` | same cast when joining `economy`                                                      |
| `[Get household.bru](../../apps/api/bruno/Household/Get%20household.bru)`                                                                      | response shape of the write `.bru` files                                              |


`openapi.json` / `pnpm generate` is frontend's job. Do not make it a stop-when.

**Write rules.** Every field optional on link — an empty body plus `is_child` declares a person. Names may be null. Trim names in setters before validation. An omitted optional key **skips**; send JSON `null` to clear. Snake_case `[JsonPropertyName]`, like GET. `is_part_time` is child-only (check already in 273); on an adult it is 4xx. `is_child` is household role, not age: a new child already 18 still links and lands in `children[]`. `is_eighteen_or_above` is derived from date of birth; it does not refuse the write or move the row.

**PATCH /person/{id}** is a **partial save**. An omitted key is a skip, not a clear — `PATCH` with only `first_name` leaves job, date of birth and the rest untouched. Send JSON `null` to clear a field. This is a different DTO from today's `UpdatePersonRequest` (self profile: address, zip, city; names cannot be cleared). Do not overload that class.

**PATCH /person** (no id) stays the caller's own profile. Email and phone on a **logged-in** member stay there, not on `PATCH /person/{id}`. A placeholder may receive email/phone on the id patch.


| Field                           | Wire     | On link / patch                                               |
| ------------------------------- | -------- | ------------------------------------------------------------- |
| `id`                            | uuid     | server-assigned — on GET; path param on patch; body on unlink |
| `is_child`                      | boolean  | required on **link**; discriminator; not on patch             |
| `first_name` · `last_name`      | string   | null                                                          |
| `date_of_birth`                 | ISO date | null                                                          |
| `age`                           | int      | derived — not on the write DTO                                |
| `job_title`                     | string   | null; adult-only in practice (children stay null)             |
| `hired_on`                      | ISO date | null; adult-only                                              |
| `seniority_years`               | int      | derived                                                       |
| `email`                         | string   | null; rejected when **that** person has a login               |
| `phone`                         | string   | null; same                                                    |
| `economy`                       | object   | adult only; omit skips; nested current figures, not history  |
| `economy.gross_income_monthly`  | number   | never null on GET household; omit skips; `0` is a value      |
| `economy.net_income_monthly`     | number   | ≤ gross; ≤ `MAX_INCOME_MONTHLY_DKK`                           |
| `is_part_time`                  | boolean  | child-only; defaults false on a new child                     |
| `is_eighteen_or_above`          | boolean  | derived from date of birth — does not refuse link or move the row |
| `has_login` · `is_self`         | boolean  | derived — not on the write DTO                                |




Nested <c>economy</c> on a child body is 4xx. Income figures cannot be JSON <c>null</c> — omit the key or send a number (including `0`). Named constants: `HouseholdFieldRules.MaxHouseholdAdults` (2), `HouseholdFieldRules.MaxChildren` (10), `PersonFieldRules.MaxIncomeMonthlyDkk` (10_000_000). Do not repeat the numbers on the DTO.

## 1. Person patch + household link/unlink DTOs + routes

Api-laget only. Handlers may return 501. No generate. No SQL.

**Add**

- `apps/api/src/FinoboPlatform.Api/Modules/Household/Requests/LinkPersonRequest.cs` — `is_child` plus the optional identity fields
- `apps/api/src/FinoboPlatform.Api/Modules/Household/Requests/UnlinkPersonRequest.cs` — `person_id`
- `apps/api/src/FinoboPlatform.Api/Modules/Person/Requests/UpdateHouseholdPersonRequest.cs` — the patch body (no `is_child`)

**Edit**

- `HouseholdRoutes.cs` — `/link`, `/unlink`, operation ids `linkHouseholdPerson`, `unlinkHouseholdPerson`
- `HouseholdEndpoints.cs` — `MapPost` for both, same group as GET, same guards (`RequireAuth` + `RequirePhoneConfirmed`). Response type `GetHouseholdResponse`
- `PersonRoutes.cs` — `/person/{id}`, `/person/{id}/economy`, `/person/{id}/economy/history`; operation ids `updateHouseholdPerson`, `getPersonEconomy`, `getPersonEconomyHistory`
- `PersonEndpoints.cs` — `MapPatch` `/{id}` and the two economy `MapGet`s on the existing person group, same guards. Patch response type `GetHouseholdResponse` (household view after the identity write, not the self-profile DTO). Economy responses `EconomyResponse` / `EconomyHistoryResponse`

No `packages/api-contracts/src/household`.

**Stop when:** the three operations are mapped. `GET /household` still has the income keys (273 shipped them as always-null). Subtask 4 makes them numbers, never null.

## 2. SQL: caps + platform.economy

No C# handlers here. No backfill. Not `household_invite` (03).

**Add** `apps/api/tools/FinoboPlatform.Migrator/Sql/Schema/<timestamp>_household_economy.sql` — cap triggers and `platform.economy`.

Triggers:

- At most `MAX_HOUSEHOLD_ADULTS` adult rows (`is_child = false`, `household_id is not null`) per household
- At most `MAX_CHILDREN` child rows (`is_child = true`, `household_id is not null`) per household
- Refuse an economy row whose person has `is_child = true`
- Every adult with a `household_id` has at least one economy row (insert the first in the same transaction as the person)

Provisioning already clamps adults/children; the first two triggers stop link from making a third adult or an eleventh child.

`platform.economy` is five columns on purpose. One row is one recorded pair. There are no history columns and no `previous_*` columns. History is the other rows for that `person_id`.

`created_at` is when that pair was written (`default now()`). It is storage, not a GET field. It orders the rows: oldest first into `gross_income_history` / `net_income_history` on `GET /person/{id}/economy/history`; the latest row is current on nested `economy` and on `GET /person/{id}/economy`. A graph reads those two number arrays, not timestamps.

Write sends only the nested current pair. GET household and `GET /person/{id}/economy` fold the latest row:

```json
"economy": {
  "gross_income_monthly": 45000,
  "net_income_monthly": 28000
}
```

History is a separate read:

```json
{
  "gross_income_history": [40000, 45000],
  "net_income_history": [25000, 28000]
}
```

RLS like household: `select` when that person's `household_id = current_household_id()`; `grant select` to `authenticated`; **no write policies** — writes are `service_role` through `HouseholdRepository`. Both adults read each other's economy rows.

```sql
create table platform.economy (
  id uuid primary key default gen_random_uuid(),
  person_id uuid not null references platform.person (id) on delete cascade,
  created_at timestamptz not null default now(),
  gross_income_monthly numeric(12, 2) not null default 0,
  net_income_monthly numeric(12, 2) not null default 0,
  constraint economy_net_within_gross
    check (net_income_monthly <= gross_income_monthly)
);

create index economy_person_created_at on platform.economy (person_id, created_at);
```

Backfill in the same migration: every existing adult (`is_child = false`, `household_id is not null`) gets a first economy row at `0` / `0` if they do not have one. The migration must work with the release running in prod ([the rule](../../docs/api/reference/schema-migrations.md#a-migration-must-work-with-the-release-running-in-prod)); `pnpm dev:reset` is enough locally.

Extend the mermaid in `apps/api/docs/modules/household.md`: one `person` table, discriminator `is_child` (STI / TPH), `person ||--|{ economy` (one or more rows per adult).

**Edit after migrate** (do not hand-edit entities)

- Re-scaffold `PlatformDbContext` + `Persistence/Entities/` per `[data-layer.md](../../apps/api/docs/reference/data-layer.md#re-scaffolding-the-dbcontext)`. Expect an `Economy` entity. `ScaffoldDriftTests` fails until this matches.

**Edit**

- `apps/api/tests/FinoboPlatform.IntegrationTests/Persistence/PolicyMatrix.cs` — `economy: select household`

**Stop when:** `pnpm dev:reset` applies clean; a child person cannot get an economy row; a third adult insert fails in SQL; an 11th child insert fails in SQL; `net > gross` fails the check; every adult has an economy row at 0 / 0.

## 3. POST /household/link + signup counts

Inserts a `platform.person` row in the caller's household and sets the three link columns. `is_child` chooses the cap and which GET array the row lands in — household role, not age, so date of birth at or past 18 does not refuse the link. Optional body fields land on that row. Empty body plus `is_child` is valid (placeholder, names null). Job title / hired_on on a child stay null.

An **adult** always gets a first `platform.economy` row in the same transaction: `0` / `0`, or the figures in the body. That first pair is both current and the only history point. Do not insert economy for a child.

Also edit `HouseholdRepository.CreateAsync`: every adult it inserts (the caller and the extra placeholders) gets the same `0` / `0` economy row. 273 did not; this story does.

This subtask owns the store write and the C# that calls it. It also stops treating `int adults` / `int children` as a household fact: they are signup input that become person rows.

**Edit**

- `IHouseholdRepository.cs` + `HouseholdRepository.cs` — link (EF Core, same `service_role` scope as `CreateAsync`, household row `FOR UPDATE` first). Do **not** add `HouseholdRpc`. Fail with a readable error before the trigger when the cap is full. Drop the private min/max ints; clamp against `MAX_HOUSEHOLD_ADULTS` / `MAX_CHILDREN`
- `HouseholdService.cs` — call the store; map the cap to `ConflictException` (409); re-read and return the GET snapshot
- `HouseholdEndpoints.cs` — replace 501; return `GetHouseholdResponse`
- `HouseholdMessages.cs` — link failure text
- `[CreateAccountRequest.cs](../../apps/api/src/FinoboPlatform.Api/Modules/Onboarding/Requests/CreateAccountRequest.cs)` — optional `adults` (1–2, omit → 1) and `children` (0–10, omit → 0)
- `[create-account.ts](../../packages/api-contracts/src/onboarding/create-account.ts)` — same fields (hand-written contract; web still reads `src/`)
- `AccountRegistration` — carry both counts
- `OnboardingService.RegisterAsync` — pass `adults` and `children` instead of `1, 0`; rewrite the comment that says more members come via invite
- `apps/api/docs/modules/household.md` — provisioning paragraph: default 1 / 0, create-account can insert more; count = row count, not an int column

**Stop when:** POST link on a one-adult household with `is_child: false` returns two adults; a third adult is 409; `{"is_child":false}` and `{"is_child":true}` are 2xx; create-account with `adults: 2, children: 2` leaves those rows (names null) without a later link; a new child already 18 is 2xx in `children[]` with `is_eighteen_or_above: true`.

## 4. PATCH /person/{id} + GET income

Updates identity/employment on the person row. On an adult, a changed income **inserts** a new economy row; current is then the latest. `decimal` → `double` in the repository (Dashboard), not on the DTO. Not a household route.

**Edit**

- Person service / repository (or household repository if the write must run `service_role` to see other members — prefer one `service_role` write, same as link, rather than stretching the caller's `authenticated` person scope onto someone else's row)
- `PersonEndpoints.cs` — replace 501; return `GetHouseholdResponse`
- Reject `email` / `phone` with 4xx when **that** person has a login (`auth_user_id` set). Adult 1's own email/phone stay on `PATCH /person` (no id)
- Income omitted → skip. Income sent → same numbers are a no-op. A different pair inside `IncomeCorrectionWindow` rewrites the latest amounts and leaves `created_at`. After the window, insert a new row. JSON `null` → 4xx. `0` is a value.
- `net ≤ gross` is also a check constraint — map that SQLSTATE to 4xx rather than 500
- Nested <c>economy</c> on a child → 4xx
- `HouseholdMemberRow` + `HouseholdPersonSnapshot` + `HouseholdPersonResponse.From` — carry current (never null on an adult); children stay `economy: null`. The same current pair is `GET /person/{id}/economy`. History arrays are `GET /person/{id}/economy/history`, not nested on the household person.
- `HouseholdRepository` read — join `economy` (every adult has a row); `decimal` → `double` here
- Unknown id, or an id that belongs to another household → 404

**Stop when:** PATCH updates a placeholder and returns the full household; email/phone on a logged-in person is 4xx; GET household and `GET /person/{id}/economy` income is `0` not `null` on a new adult; `GET /person/{id}/economy/history` is `[0]` / `[0]` on that adult; a second PATCH inside the window rewrites that row, and a PATCH after the window appends so the histories end with the new current.

## 5. POST /household/unlink + tests, Bruno

Unlink is **membership**. Function/method name: `unlink_household_person`.


| Target                            | Who                  | Effect                                           |
| --------------------------------- | -------------------- | ------------------------------------------------ |
| A placeholder (no `auth_user_id`) | the other adult      | delete the `person` row. Economy cascades.       |
| A child                           | either adult         | delete the `person` row (children have no login) |
| An adult with a login             | nobody on this route | 4xx — leave is 400, not this story               |
| The last adult with a login       | nobody               | unlink is already 4xx because they have a login  |


**Add**

- `apps/api/bruno/Household/Link person.bru`
- `apps/api/bruno/Household/Unlink person.bru`
- `apps/api/bruno/Person/Update household person.bru`
- `apps/api/tests/FinoboPlatform.ContractTests/Modules/Household/HouseholdPersonRequestValidationTests.cs`
- Extra facts on `HouseholdEndpointTests.cs` — 401, 403 without confirmed phone, 409 on a third adult, 409 on an 11th child, 4xx unlink of a logged-in adult, 404 on a foreign id, 2xx on a new child already 18 (in `children[]`, `is_eighteen_or_above` true), 4xx nested `economy` on a child, 4xx JSON `null` on income figures
- Integration tests under `Modules/Household/` — link adult then GET → 2 adults, income `0` / `0`, histories `[0]`; unlink placeholder → 1 adult; unlink of the caller (has login) → 4xx; link two children then unlink one → GET shows one; create-account with `adults: 2, children: 2` → GET has those rows (names null) without a prior link; `is_part_time` defaults false; an existing child whose birthday has passed 18 still patches; PATCH income inside the window rewrites the latest amounts without a new history element; a PATCH after the window appends, and the old figures stay in the arrays
- Unit tests on the snapshot income fields (0 default, history grows after a change)

**Edit**

- Port / repository / service / endpoints — unlink; return `GetHouseholdResponse`
- `ScriptedHouseholdRepository` — the new port methods. This double is the in-memory `IHouseholdRepository` for contract tests (no Postgres). `CreateAsync` is a no-op; the GET fixture is `StoredHousehold()`. Each new store method needs a scriptable implementation so the host can return 2xx / 409 / 404 without a database
- `apps/api/docs/modules/household.md` — membership writes are link/unlink; identity is `PATCH /person/{id}`; GET income is live; mermaid has `economy`

**Stop when:** unlinking a placeholder Adult 2 leaves one adult (economy cascades); unlinking a child deletes that row; GET income is never null on an adult; `dotnet test` and `dotnet format --verify-no-changes` clean; PR ready for review.