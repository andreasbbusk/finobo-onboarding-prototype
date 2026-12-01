# The Postgres function layer

Six `platform` functions do the writes that must not be able to half-happen, and one
read that must not be able to see another person's row. Each is `SECURITY DEFINER`,
each commits its whole flow in one transaction, and each is reached from exactly one
thin wrapper in `Infrastructure/Persistence/Rpc/`. This page is the function-level
story: which role each one must run as, what its jsonb arguments have to be spelled,
and where the grants actually stand. Household provisioning is not among them —
`HouseholdRepository` writes those rows through EF Core.

The connection and the scope those wrappers run inside are
[the data layer](data-layer.md) and [the RLS scope](rls-scope.md). What the modules do
with the results is [`calculators`](../modules/calculators.md),
[`onboarding`](../modules/onboarding.md) and [`person`](../modules/person.md). Household
writes are in [`household`](../modules/household.md).

```mermaid
flowchart TD
    Svc(["An application service"]) --> Wrap["A wrapper in Persistence/Rpc/<br/>binds named parameters"]
    Wrap --> Scope{"Which scope is the<br/>connection in?"}
    Scope -- "ForBackendAsync — service_role" --> Five["start_onboarding_session<br/>save_onboarding_goals<br/>save_onboarding_loans<br/>save_contact_with_consents<br/>create_calculator_run"]
    Scope -- "the caller's own — authenticated" --> One["append_consent_event"]
    Five --> Def["SECURITY DEFINER, search_path empty<br/>one transaction, all or nothing"]
    One --> Def
    Def --> Rows[("platform tables")]
    Five -. "called as authenticated" .-> Denied["42501 permission denied for function"]
    One -. "called as service_role" .-> NoClaims["28000 authentication required"]
```

## The six reachable functions

**Reachable** means a wrapper binds it. That is the definition worth keeping, because a
function no wrapper calls is a function the API cannot reach at all.

| Function | Runs as | Returns | What it does |
| --- | --- | --- | --- |
| `start_onboarding_session(uuid, jsonb, numeric, text)` | `service_role` | the property id | Creates the onboarding property, its person link and the optional initial valuation |
| `save_onboarding_goals(uuid, jsonb)` | `service_role` | void | Replaces the person's goal set, delete plus insert |
| `save_onboarding_loans(uuid, jsonb, uuid)` | `service_role` | void | Replaces the loan set with its links and mortgage detail |
| `save_contact_with_consents(uuid, text, text, text, jsonb, text, text)` | `service_role` | void | Writes contact PII onto the person together with its consent events |
| `create_calculator_run(uuid, text, jsonb, jsonb, jsonb)` | `service_role` | the run id | Writes the run, its audit and its figures |
| `append_consent_event(text, boolean, text)` | `authenticated` | the stored row | Appends one consent event for the caller |

Two properties are worth stating because a caller can get them wrong without a
compile error.

**Replacing a set is a hard delete plus an insert**, which is what makes a
back-navigation re-submit idempotent instead of duplicating. `save_onboarding_loans` is the
exception: loans are only ever soft-deleted, so it stamps every superseded loan with `deleted_at`
and the reason `onboarding_resubmit`, and a re-submitted id is revived with its new values.

**A refusal is the function's own, not a constraint's.** `save_onboarding_goals` and
`save_contact_with_consents` reject an empty jsonb array with `22023`, and the consent
one is the database-level guarantee that contact PII never lands without a consent
record. `start_onboarding_session` takes the valuation amount and its provenance as two
separate arguments and rejects an amount without a source rather than assuming one — so
`p_value_source` has no real default even though it is declared `default null`.

## `append_consent_event` is the one that runs as the caller

It is the easiest scope in the codebase to get wrong, because getting it wrong still
works. The function derives its person from `auth.uid()` and has no person argument, so
run as `service_role` it raises `28000` from its own first statement; run as
`authenticated` with no person row it raises `P0002`. The backend policy grants
`service_role` every row, so the function's own `auth.uid()` check is the only gate —
which means a version of this called in a backend scope would appear to work today.

Its result is read untracked deliberately. The function has already performed the
insert, so a tracked entity would make the next `SaveChanges` try to write the same row
a second time.

The reader it calls, `get_current_consent_policy_version()`, is `SECURITY DEFINER` too
and revoked from every client role: it reads the RLS-locked policy registry, and an
`INVOKER` reader would run as `authenticated` and see no row at all.

## `SECURITY DEFINER` with an empty `search_path`

Every one of these functions declares `security definer` and `set search_path = ''`.
The empty search path is what forces every identifier inside the body to be
schema-qualified, so a table or operator planted in a schema the caller can write
cannot be resolved ahead of the intended one. It is not decoration: `SECURITY DEFINER`
without it is the standard privilege-escalation shape.

`set_updated_at()` is the one `security invoker` function in the schema, because
stamping `updated_at` needs no privilege the writer does not already have.

## The grant matrix

Postgres grants `EXECUTE` on a new function to `PUBLIC` by default, so a grant to
`service_role` alone does not narrow anything. Every reachable function therefore
carries an explicit revoke first:

| Function | `revoke execute … from public, anon, authenticated` | `grant execute … to` |
| --- | --- | --- |
| `start_onboarding_session` | yes | `service_role` |
| `save_onboarding_goals` | yes | `service_role` |
| `save_onboarding_loans` | yes | `service_role` |
| `save_contact_with_consents` | yes | `service_role` |
| `create_calculator_run` | yes | `service_role` |
| `get_current_consent_policy_version` | yes | nothing — callers are other functions |
| the three `consent_policy_version` schedulers | yes | `service_role`, for operators; no API path calls them |
| `append_consent_event` | `public` only, by `20260930120000_drop_dead_objects_and_anon.sql` | `authenticated` |
| `current_household_id` | from `public` and `anon` only | `authenticated` — RLS helper, no wrapper |

`current_household_id` is not reachable: no wrapper binds it. Household RLS
policies call it, so the querying role needs `EXECUTE`. The migration revokes
`public` and `anon` and grants `authenticated`. Default privileges still give
`service_role` execute. The body is adult-only (`and not is_child`): a signed-in
child must not traverse to the rest of the household through those policies.

`alter default privileges in schema platform grant execute on functions to
service_role` in the initial migration is what supplies the `service_role` half where
no explicit grant appears.

A `create or replace` preserves existing privileges; a `drop` followed by a create does
not. `20260805140000_otp_auth_phone_confirm.sql` drops and recreates a function and
re-revokes it in the same file — which is the pattern to copy, because the reset is silent.

### What still carries `PUBLIC` execute, and why it is not the same defect

One of the 9 functions in the `platform` schema is not revoked from `PUBLIC`. Recount it
against a freshly migrated database:

```sql
select p.proname, pg_get_function_result(p.oid)
  from pg_catalog.pg_proc p
  join pg_catalog.pg_namespace n on n.oid = p.pronamespace
 where n.nspname = 'platform'
   and (p.proacl is null
        or exists (select 1 from aclexplode(p.proacl) a
                    where a.grantee = 0 and a.privilege_type = 'EXECUTE'));
```

The `proacl is null` half is not redundant: a function nobody has granted or revoked
anything on carries no ACL at all, and `EXECUTE` to `PUBLIC` is what Postgres gives it
by default.

That one is `set_updated_at`, and it cannot be used to reach a row: it returns `trigger`,
which Postgres refuses to call from SQL at all — *trigger functions can only be called
as triggers*.

`append_consent_event` carried `PUBLIC` execute too, because the migration that created it
granted it to `authenticated` and never revoked what `create function` left on `PUBLIC`.
That was D31, and `20260930120000_drop_dead_objects_and_anon.sql` closes it. `authenticated`
may also execute `current_household_id`, the household RLS helper above. The behaviour
is pinned both ways: `RpcGrantTests.Public_may_execute_no_platform_function_beyond_the_trigger_helper`
and `Authenticated_may_execute_append_consent_event_and_nothing_else`, and the
authenticated pin has to name `current_household_id` beside `append_consent_event`.

The five explicit revokes exist because `platform.merge_onboarding_person` was callable
by `anon` from 2026-07-02 to 2026-07-08. That function has since been dropped outright.

### What guards the matrix

`RpcGrantTests` in `FinoboPlatform.IntegrationTests` is the executable copy of this
table, and it is stronger than a reading of the migrations in three ways worth knowing
before trusting either.

It reads `has_function_privilege` out of `pg_catalog` rather than counting revokes in
migration text, so it sees the *effective* grant. It asserts each refusal by message
and not only by `42501`, because a renamed function answers `42883` rather than
`42501`, and a revoked table grant, an unscoped statement and a policy refusal all
answer `42501` — so "it threw" cannot tell a missing grant from a missing function.
And it pairs every refusal with the same call succeeding in the other scope *and*
counts the row that call wrote, which is what leaves the grant as the only difference
between the two answers.

`RpcGrantMatrix` is compared against the wrappers by name rather than by count, so a
slice that adds one wrapper and drops another cannot keep the total at six while
silently stopping covering what the wrappers call.

## The jsonb arguments bind by key name, never by position

`jsonb_to_record` and `jsonb_to_recordset` match JSON object keys against the column
list by **name**. A key spelled differently is not an error — it is a silently NULL
column. That is why the row shapes in `Rpc/` are records with explicit
`[JsonPropertyName]` values rather than a serializer naming policy, and why a rename on
either side has to be made on both.

| Argument | Column list |
| --- | --- |
| `start_onboarding_session.p_property` | `address text, zip_code integer, city text, property_type text, square_meters integer` |
| `save_onboarding_goals.p_goals` | `kind text, free_text text` |
| `save_onboarding_loans.p_loans` | `id uuid, category text, remaining_debt numeric(12,2), interest_rate numeric(10,4), remaining_term_years integer, rate_type text, repayment text, note text, monthly_payment numeric(14,2)` — scanned again for `realkredit` rows as `id uuid, category text, variable_subtype text, other_variable_rate_type text, refinancing_date timestamptz` |
| `save_contact_with_consents.p_consents` | `consent_type text, granted boolean` |
| `create_calculator_run.p_refinancing` | `rules_version text, current_monthly_payment numeric, new_monthly_payment numeric, monthly_savings numeric, yearly_savings numeric, debt_reduction numeric, free_equity numeric, loan_to_value numeric` |

The column lists live in `apps/api/tools/FinoboPlatform.Migrator/Sql/Schema/20260731130000_onboarding_registration.sql`,
`20260805130000_remove_anon_onboarding.sql`,
`20261023140000_loan_to_value.sql`, `20261028120000_onboarding_goal_kinds.sql` and
`20261102120000_loan_monthly_payment.sql`.

**Two of `create_calculator_run`'s three jsonb arguments are camelCase and the third is
snake_case, and that is not an inconsistency to tidy.** `p_input` and `p_output` are
opaque audit blobs stored as written and never destructured; `p_refinancing` is read
through the column list above, so its keys are load-bearing in a way the other two
keys are not.

**Every loan row must carry an id.** `save_onboarding_loans` scans the same recordset
four times — soft delete, insert, link, mortgage detail — and only an id makes those scans
line up; the function rejects a null or duplicated `id` itself. `LoanInput.ToLoan`
generates one where the client sent none, before the write rather than inside it, so
the calculator run that follows can name the same rows.

**An empty array is refused.** `p_goals`, `p_loans` and `p_consents` are each refused
empty.

## Two shapes exist only to stop a transposition

`ContactConsentWrite` and `CalculatorRunWrite` are records rather than loose
parameters, and the reason is not tidiness. Five consecutive `string` parameters at a
call site are trivially transposable, and swapping `first_name` with `last_name` — or
`email` with `phone` — writes wrong PII that no type check catches. Two adjacent jsonb
strings are the same problem: swapping `p_input` with `p_output` writes an audit row
that reads plausibly and is wrong.

`ContactConsentWrite.Source` is always stated by the caller even though the function
defaults it to `signup_form`, because inheriting that default would silently mislabel
the provenance of a consent record.

## Parameters declare their Postgres type

`RpcParameter` builds every `NpgsqlParameter` with an explicit `NpgsqlDbType`. Several
of these functions take defaulted arguments, and an untyped `NULL` leaves Postgres
unable to resolve which argument type was meant — a resolution failure rather than a
wrong result. Declaring the type is also what keeps a jsonb argument from being sent as
`text`.

## The calculator archive is not what a caller reads

`create_calculator_run` writes three rows in one transaction: `calculator_run` (the
person, the calculator key and the time), `calculator_audit` (the input, with each loan's
id, and the output, under the run's id) and `calculator_result_refinancing` (the figures,
under the same id). A caller reads the run and its figures; `input` and `output` are never
read back on a user-facing path.

**A run whose loan ids do not match its loans is refused in the wrapper.** The audit pairs
each loan with its id by position, so a mismatch would name the wrong loan or drop one.
Throwing makes it an opaque 500 with a Sentry Issue rather than an audit nobody can trust.
