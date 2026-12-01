# Household module

**Written:** 2026-09-02 · **Updated:** 2026-09-18.

Field tables and the endpoint list live in [data-model.md](data-model.md). Slice files below are the work split — copy each `##` into Jira as a subtask. One Historie per slice, one PR per slice. 251 is backend only. 400 adds a thin web landing page so the invite mail has somewhere to go.

**273 is in the tree.** GET, signup provisioning, `platform.household` and the person-link columns exist. Provisioning is `HouseholdRepository.CreateAsync` (EF Core in a `service_role` scope) — there is no `HouseholdRpc` and no `platform.create_household`. Later slices add writes on top of that module. Do not recreate them.

**Adults and children are one resource: person.** They share `platform.person`. `is_child` is the discriminator — **single-table inheritance (STI)** / EF **table-per-hierarchy (TPH)**. GET projects rows into `adults[]` and `children[]`. There is no adults table, no children table, and no per-type write route.

**Household owns membership** (`GET`, `POST /household/link`, `POST /household/unlink`). **Person owns identity** (`PATCH /person/{id}`) and **income reads** (`GET /person/{id}/economy`, `GET /person/{id}/economy/history`). **Economy holds income** — created in 251, append-only rows per adult from insert, linked by `person_id`. Gross/net default **0**, never null. A change within 5 days rewrites the latest amounts; after that it inserts a new row. Current is the latest pair (nested on GET household and on `GET /person/{id}/economy`); history arrays include current as the last element and are a separate fetch.

**Every household write returns `GetHouseholdResponse`** (the same shape as GET), including person patch — except invite send / revoke / accept / leave in [03](03-invites-and-leaving.md), which return **204** only. GET is how the UI sees those results.

**Invite / leave (PLAT-400)** is [03](03-invites-and-leaving.md). Implement it as its own PR after 251.

Out of scope for 251: UI, PLAT-385, HubSpot, invite, leave.

## Stories

| # | Historie | File | Depends on |
| - | -------- | ---- | ---------- |
| 1 | [PLAT-273](https://finobo-aps.atlassian.net/browse/PLAT-273) | [01](01-provisioning-and-get-household.md) | — (done) |
| 2 | [PLAT-251](https://finobo-aps.atlassian.net/browse/PLAT-251) | [02](02-persons.md) | 273 |
| 3 | [PLAT-400](https://finobo-aps.atlassian.net/browse/PLAT-400) | [03](03-invites-and-leaving.md) | 273 + 251 |

## Folders 251 touches

The module already lives in these places. 251 adds files next to what 273 put there — and on Person, because identity writes belong there.

| Layer | Folder |
| ----- | ------ |
| HTTP | `apps/api/src/FinoboPlatform.Api/Modules/Household/`, `…/Person/` |
| Domain | `apps/api/src/FinoboPlatform.Core/Modules/Household/` |
| Store | `apps/api/src/FinoboPlatform.Infrastructure/Persistence/Households/` |
| SQL | `apps/api/tools/FinoboPlatform.Migrator/Sql/Schema/` |
| Docs | `apps/api/docs/modules/household.md` |
| Tests | `apps/api/tests/FinoboPlatform.ContractTests/Modules/Household/`, `IntegrationTests/Modules/Household/`, `IntegrationTests/Persistence/` (matrices) |
| Bruno | `apps/api/bruno/Household/`, `apps/api/bruno/Person/` |

Re-scaffold after every new table: `PlatformDbContext.cs` + `Persistence/Entities/` per [`data-layer.md`](../../apps/api/docs/reference/data-layer.md#re-scaffolding-the-dbcontext). Never hand-edit those. 251 adds `platform.economy` — expect an `Economy` entity.

## Caps

Put household-size caps as named constants in the Household module (`HouseholdFieldRules`). Put the income cap on `PersonFieldRules`. The SQL triggers and the write paths use the same numbers.

| Name | Value | Where | When |
| ---- | ----- | ----- | ---- |
| `MAX_HOUSEHOLD_ADULTS` | 2 | `HouseholdFieldRules` | 251 — SQL trigger + link |
| `MAX_CHILDREN` | 10 | `HouseholdFieldRules` | 251 — SQL trigger + link |
| `InviteTtl` | 1 day | `HouseholdFieldRules` | 400 — default `expires_at`; `Household:InviteTtl` can shorten in tests |
| `MAX_INCOME_MONTHLY_DKK` | 10_000_000 | `PersonFieldRules` | 251 — economy check + person patch |

## Endpoints in 251

| Verb | Path | Module | Authority |
| ---- | ---- | ------ | --------- |
| GET | `/household` | Household | either adult (already shipped) |
| POST | `/household/link` | Household | either adult — empty body + `is_child` declares a person |
| POST | `/household/unlink` | Household | placeholder / child only; logged-in adult is 4xx |
| PATCH | `/person/{id}` | Person | either adult — `email` / `phone` rejected when **that** person has a login |

There is **no** `POST /household/adults`, **no** `PUT`/`PATCH /household/adults/{id}`, **no** `DELETE /household/adults/{id}`, **no** `PUT /household/children`.

Logged-in leave is 400, not this story. Unlink of a logged-in adult is 4xx here.

## Locked (251)

- One table, one discriminator: `platform.person.is_child`. STI / TPH. GET arrays are a projection. `is_child` is household role, not age: a 19-year-old still at home links as a child, stays in `children[]`, and never gets an economy row. Adult cap is two borrowers.
- Household HTTP after GET is link and unlink. Identity is `PATCH /person/{id}`. Income lives in `platform.economy`, created in 251 — an adult is linked by `person_id` from insert (`0` / `0`). GET never returns null income on an adult. A change within 5 days rewrites the latest amounts; after that it inserts a new row. Current is nested on household and `GET /person/{id}/economy`. `GET /person/{id}/economy/history` includes current as the last element. Children never get a row.
- Person writes are a **partial save** (PATCH). An omitted key is a **skip**, not a clear. Send JSON `null` to clear a field — except income, which is never null (omit or send a number, including `0`). `first_name` and `last_name` are **nullable** on a household member — `POST /household/link` with `{"is_child":false}` creates an empty Adult 2. Unknown keys are rejected.
- `GET /household` is how the UI loads people. Each member has `id` (person uuid). Unfilled identity fields are `null`. Income on an adult is `0` until someone sends a figure.
- Link inserts a person row already in the household. Unlink of a no-login person **deletes** the row (D7); economy cascades. Unlink of a logged-in adult is 4xx until leave exists in 400.
- Cap is two adult **rows** and ten child **rows**.
- Signup counts are **input only**. They become person rows; they are never stored on `household`. 273 hardcodes `CreateHousehold(personId, 1, 0)` and private min/max ints on the repository — 251 wires create-account (`adults` 1–2 omit → 1, `children` 0–10 omit → 0), uses `MAX_HOUSEHOLD_ADULTS` / `MAX_CHILDREN`, and updates the onboarding comment plus `household.md`. After that, “how many adults” is `GET /household`.adults.length. If the caller sent no extras, they add them later with `POST /household/link`. Do not call `CreateHousehold` a second time to grow the household — it is idempotent and returns the existing id.

## Later writes

Provisioning (273) is `HouseholdRepository.CreateAsync`. There is no `create_household` function. 251 adds methods on that same repository (EF Core, `service_role` scope):

| Operation | Slice |
| -------- | ----- |
| link person | 251 |
| unlink person | 251 |
| patch person identity + income | 251 (Person module; income inserts a new economy row when the figures change) |

Invite / revoke / accept / leave stay in 400. Do not add them here.
