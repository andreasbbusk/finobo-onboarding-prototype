# Household data model

Source: Claude artifact (pasted 2026-09-07). Slice files in this folder implement this document. Wire keys in the API stay snake_case (PLAT-273); camelCase below is the artifact's documentation names.

**251 is persons, not invite.** Invite / leave (D9, the invite resource, `household_invite`, Acceptance) are specified in [03-invites-and-leaving.md](03-invites-and-leaving.md). Do not implement them in 251.

## Decisions

### D1

household stores nothing derivable from the people in it — no care counts, no `adult_count`, no `children_count`.

Two copies of one fact need an invariant, and the invariant is what breaks silently.

### D2

The calculator asks how many adults and children live in the household. Those answers create that many empty person rows; the numbers themselves are never stored. After signup they exist only as `CreateAsync` / create-account parameters — not as columns, not on GET, not updated on link or unlink.

The rows are then the only record of who is in the household, so there is no second number that can disagree with them. “How many adults” is `adults.Count`.

### D3

A person’s link to a household is three columns on `platform.person`: `household_id`, `is_child`, `is_part_time`. No join table, no ordinal.

They are set and cleared by the same writes, and `current_household_id()` stays a single column lookup on the read path.

### D4

`is_part_time` may only be true for a child.

Structural, not a convention. An adult has no care arrangement.

### D5

`adults` is ordered `(created_at, id)` — identical for every caller.

A caller-relative order flips per request once two people can sign in.

### D6

`auth_user_id` decides removal authority: you may remove a person with no login; once they have one, only they may leave.

Neither adult can remove the other.

### D7

Removing a person with no login deletes their person row. A person with a login only loses the household link.

Someone without a login exists only inside this household; someone with one owns their row.

### D8

A person cannot leave a household as its last adult with a login.

A household nobody can sign in to is unreachable data.

### D9

`household_invite` is its own table. Accepting abandons the accepter’s own household. Never merge.

One household per person, so acceptance must resolve the conflict.

### D10

A field belongs to `person` if it would still be true the day the household dissolved.

Decides where every future field goes without re-arguing it.

### D11

Income lives in `economy`, append-only rows per adult, first row created in the same transaction as the person (provision / link). Default gross and net are **0** — never null, never a missing first row. The person is linked by `economy.person_id`. Not columns on `person`.

A different gross or net within `PersonFieldRules.IncomeCorrectionWindow` (5 days) rewrites the latest row's amounts and leaves `created_at`. After that, a change inserts a new row. GET current is the latest — nested on household **and** `GET /person/{id}/economy`. `GET /person/{id}/economy/history` returns `gross_income_history` / `net_income_history` — every recorded figure, oldest first; the last element is current. A graph reads only the histories. Isolates the one part of a person expected to grow. A child must never have a row.

### D12

Adults and children are the same resource: `platform.person`. `is_child` is the discriminator — household role, not age — single-table inheritance (STI) / table-per-hierarchy (TPH). A child over 18 stays in `children[]` and never gets an economy row.

GET projects rows into `adults[]` and `children[]`. Writes are person: household **link** / **unlink**, person **PATCH**. No adults table, no children table, no per-type write route.

## Contract

`packages/api-contracts/src/household/`. Settled before the migration.

Read schemas are unbounded. Write schemas are bounded. A stored row must never fail to be returned, so every rule below applies to what a client may write.

Nothing derived is stored. Identity writes are **PATCH**: an omitted key is a **skip**, not a clear. Send JSON `null` to clear a field. `POST /household/link` with `{"is_child":false}` (or `true`) is a valid empty person.

### Resource

```
Household {
  id
  adults    Adult[]         1..2, ordered (created_at, id)
  children  Child[]         0..10, same ordering
  invite    Invite | null   at most one live
}
```

GET and the 251 writes return this whole shape. Invite send / revoke / accept / leave return **204** only — the next GET is how the UI sees them.

### Person (adult and child)

One write shape. GET still splits the same rows into `adults[]` / `children[]` using `is_child`. Income is on the adult in the GET/PATCH contract; it is stored on `economy`, linked by `person_id`.

| Field | Wire | Write rule |
| ----- | ---- | ---------- |
| `id` | uuid | server-assigned — GET; path on PATCH; body on unlink |
| `isChild` | boolean | required on **link**; discriminator (role, not age); not on PATCH |
| `firstName` · `lastName` | string \| null | trimmed, 1–120, nullable |
| `dateOfBirth` | ISO date \| null | 1900-01-01 … today, UTC calendar |
| `age` | int \| null | derived |
| `jobTitle` | string \| null | trimmed, 1–120; children stay null |
| `hiredOn` | ISO date \| null | 1900-01-01 … today; children stay null |
| `seniorityYears` | int \| null | derived |
| `email` | string \| null | email format · rejected with a login |
| `phone` | string \| null | Danish mobile · rejected with a login |
| `economy` | object | adult only; omit skips; write is current figures; GET household is current only |
| `grossIncomeMonthly` | number | nested on `economy` and `GET /person/{id}/economy`; ≥ 0, ≤ `MAX_INCOME_MONTHLY_DKK`; never null on GET (default 0) |
| `netIncomeMonthly` | number | nested on `economy` and `GET /person/{id}/economy`; ≥ 0, ≤ gross; never null on GET (default 0) |
| `grossIncomeHistory` | number[] | `GET /person/{id}/economy/history` — oldest first; last element is current |
| `netIncomeHistory` | number[] | same route — same for net |
| `isPartTime` | boolean | child-only; defaults false on a new child |
| `isEighteenOrAbove` | boolean | derived from date of birth — does not refuse link or move the row |
| `hasLogin` | boolean | derived never exposes `auth_user_id` |
| `isSelf` | boolean | derived per request |

`hasLogin` and `isSelf` are what the UI renders authority from: “fjern” only when `!hasLogin`. Leave (“forlad husstanden”) is 400, not 251.

There is no replace-by-id children body. Each child is link / patch / unlink like an adult.

### Invite

`email` (joined from the invited person — not stored on the invite), `expiresAt`, `createdAt`. The row holds `invited_person_id`, not an email column. Send looks up that person by **email** on every POST and reuses them; resend is the same route. The token never appears in a response — it exists in the email URL and in a hash column. Opening the mailed link does not accept; the landing page has an Accept button. Only a live invite is on the wire.

## Invariants

| Invariant | Enforced | When |
| --------- | -------- | ---- |
| 1 ≤ adults ≤ `MAX_HOUSEHOLD_ADULTS` (2) | SQL trigger + link, under the household row lock | 251 |
| children ≤ `MAX_CHILDREN` (10) | SQL trigger + link | 251 |
| `isPartTime` only on a child | check constraint (273) | 273 |
| a supplied person id belongs to this household | repository write | 251 |
| `is_child` is role, not age: an 18+ child still links into `children[]` and never gets an economy row | link write (no age check) | 251 |
| `netIncomeMonthly` ≤ `grossIncomeMonthly` when both present | contract + check constraint | 251 |
| income ≤ `MAX_INCOME_MONTHLY_DKK` (10 000 000) | contract | 251 |
| adults ≤ `MAX_HOUSEHOLD_ADULTS` after send (when send inserts a placeholder) and after accept | repository write, under the household row lock | 400 |
| at most one live invite; issuing a second revokes the first | repository write (no unique live index) | 400 |
| the same invite email reuses one `person_id` (no extra placeholder per POST) | repository write | 400 |
| acceptance matches `invited_person_id` | repository write | 400 |
| a household always has at least one adult with a login | the leave write | 400 |

## Endpoints

Behind `RequireAuth()` and `RequirePhoneConfirmed()`, as person is — except `POST /household/invite/accept`, which is `RequireAuth` only (signup from the mailed link must not walk the onboarding OTP first).

**251**

| Route | Module | Authority |
| ----- | ------ | --------- |
| `GET /household` | Household | either adult |
| `POST /household/link` | Household | either adult — empty body + `is_child` declares a person |
| `POST /household/unlink` | Household | only when that person has no login |
| `PATCH /person/{id}` | Person | either adult — email/phone rejected when that person has a login |

Invite / accept / revoke / leave are 400. They are not 251.

**400** (all 204 except GET)

| Route | Module | Authority |
| ----- | ------ | --------- |
| `POST /household/invite` | Household | either adult — body is email + names; mails a landing link; does not accept. Same POST re-issues (revoke live, same person, new token) |
| `DELETE /household/invite` | Household | either adult — revoke the live invite |
| `POST /household/invite/accept` | Household | the invitee (signed in; phone not required) — button on the landing page, not the mailed link |
| `POST /household/leave` | Household | the caller, only themselves |

### Removal authority

| Target | Who | Effect |
| ------ | --- | ------ |
| A child | either adult | delete the person row |
| An adult with no login | the other adult | delete the person row |
| An adult with a login | only themselves | clear the three household columns |
| The last adult with a login | nobody | the leave route refuses |

Leave (“forlad husstanden”) and invite copy are 400, not 251.

## Schema

273 already added `platform.household` and the person-link columns. 251 adds cap triggers and `platform.economy`.

| | |
| - | - |
| Tables in 273 | `platform.household`; person link `household_id`, `is_child`, `is_part_time`; identity `date_of_birth`, `job_title`, `hired_on` |
| 251 | triggers: ≤ 2 adults, ≤ 10 children per household; `platform.economy` |
| Later | `platform.household_invite` (400) |
| Unchanged | `person.auth_user_id` keeps on delete set null — account deletion behaviour is untouched |
| Helper | `current_household_id()` — stable security definer, so an RLS policy on person doesn’t recurse |
| Writes | Provisioning is `HouseholdRepository.CreateAsync` (EF Core). Link / unlink / person patch (including economy inserts) go on that same repository — not a `HouseholdRpc` wrapper |

The schema carries structure only — keys, foreign keys, not null, indexes, and the check constraints. Value rules live in the contract and the repository writes.

`job_title` and `hired_on` stay on person: they describe employment, not income. Caps in 251: 1–2 adults, 0–10 children. Income: first `economy` row per adult from insert, gross/net `not null default 0`; a change rewrites the latest amounts for 5 days, then inserts another row.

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

### `platform.household`

| Column | Type | Notes |
| ------ | ---- | ----- |
| `id` | uuid PK | `gen_random_uuid()` |
| `created_at` | timestamptz | no `updated_at` — nothing writes this row after insert |

### `platform.person`

| Column | Type | Notes |
| ------ | ---- | ----- |
| `id` | uuid PK | |
| `auth_user_id` | uuid FK | unique, nullable, ON DELETE SET NULL — decides removal authority |
| `household_id` | uuid FK | HOUSEHOLD LINK — nullable, ON DELETE SET NULL |
| `is_child` | boolean | HOUSEHOLD LINK — cleared when the link is removed |
| `is_part_time` | boolean | HOUSEHOLD LINK — check (`not is_part_time or is_child`) |
| `first_name` | text | the lead's is the account name — nothing is copied at first open |
| `last_name` | text | |
| `email` | text | auth mirror with a login; unique on `lower(email)` where not null — invite accept (03 subtask 5), not the invite-table migration |
| `phone` | text | |
| `date_of_birth` | date | nullable |
| `job_title` | text | nullable |
| `hired_on` | date | nullable |

### `platform.household_invite`

| Column | Type | Notes |
| ------ | ---- | ----- |
| `id` | uuid PK | |
| `household_id` | uuid FK | not null, on delete cascade |
| `invited_by_person_id` | uuid FK | not null |
| `invited_person_id` | uuid FK | not null, on delete cascade — no email column; address lives on `person` |
| `token_hash` | text | unique, sha256 hex (`^[0-9a-f]{64}$`, `ServiceTokenSecret.Hash`) |
| `expires_at` | timestamptz | written by the API as `now() + InviteTtl` (default 1 day, `Household:InviteTtl`) |
| `accepted_at` | timestamptz | |
| `revoked_at` | timestamptz | |
| `created_at` | timestamptz | |

### `platform.economy`

| Column | Type | Notes |
| ------ | ---- | ----- |
| `id` | uuid PK | `gen_random_uuid()` |
| `person_id` | uuid FK | references person on delete cascade — many rows per adult |
| `created_at` | timestamptz | when this pair was written (`default now()`); storage only — orders latest = current and the GET history arrays; not a wire field |
| `gross_income_monthly` | numeric(12,2) | DKK, `not null default 0` |
| `net_income_monthly` | numeric(12,2) | DKK, `not null default 0` — check net is within gross |

## Provisioning

There is no create endpoint. The household is created with the account, and the calculator’s counts arrive as rows:

```
HouseholdRepository.CreateAsync(personId, adults, children)
  → lock the person row (FOR UPDATE)
  → insert the household
  → link the caller's person row, is_child false
  → insert Clamp(adults, 1, MAX_HOUSEHOLD_ADULTS) - 1 empty adult rows
  → insert Clamp(children, 0, MAX_CHILDREN) empty child rows
  → insert a first platform.economy 0 / 0 for every adult just written (251)
```

Idempotent under the row lock. An empty person row — linked to the household, every other field null — is a first-class state.

## Access

Reads run in the caller’s authenticated scope so RLS decides visibility. Every write is one `service_role` transaction in `HouseholdRepository`, because the caps and the authority rules must see rows the caller cannot. No column-level UPDATE grant is added for any household column.

Both adults read each other’s economy rows — the advisory picture is joint, and `GET /household` returns income on every adult as numbers (never null). The same current pair is `GET /person/{id}/economy`. History arrays live on `GET /person/{id}/economy/history` and include current as the last element.
