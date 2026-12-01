# loans

One read port over `platform.loan`, so the table has an owner. The calculator's
signed-in run and `GET /dashboard` both read through it.

```mermaid
flowchart TD
    Call(("ILoanRepository.ListForCallerAsync")) --> Scope["LoanRepository opens<br/>PlatformScopeFactory.ForUserAsync"]
    Scope --> Person["PersonDirectory, under person select-own"]
    Person -- "no row" --> Empty(("empty list"))
    Person --> Rows["loan left-joined to mortgage_loan,<br/>both select-own, created_at then id"]
    Rows --> List(("the caller's loans"))
    Scope -- "refused, any SQLSTATE" --> Raise(("InternalErrorException"))
```

`loans` has no HTTP half and no contract of its own; it is a read port two other modules
share, so the table's shape and its failures are one story rather than two.

## One method, in the caller's own scope

`ListForCallerAsync` takes an auth user id and answers that caller's live loans. The scope
is `ForUserAsync`, so `loan: select own` and `mortgage_loan: select own` decide which rows
exist at all, and the person id comes from the same `IPersonDirectory` port every
onboarding-adjacent module uses, resolved inside that scope. No person row is an empty
list, not a 404: this is a port, and whichever module mounts one decides what an absent
funnel means there.

**There is deliberately no privileged twin.** A backend-scoped `ListLoansAsync(personId)`
is the obvious second method, and no caller needs it: a caller holding a session reaches
the rows through the method above, and the one caller that holds none — the onboarding
calculator run — has just submitted the loans and can compute from what it submitted. The
alternative leaves a policy-free path over this table in the codebase permanently, to
spare a consumer from passing along data it already holds.

**A refused read raises `InternalErrorException`** — carrying `LoanMessages.ReadFailed` when the
loan query was refused and `AuthMessages.PersonLookupFailed` when the person lookup was, since
`PersonDirectory` classifies its own first — with the SQLSTATE on one log line and none of it on
the wire. Never the empty list: collapsing the two reports "you have no loans" during an outage.

## What `Loan` carries, and why the amounts are `decimal`

Everything onboarding writes, with the database's nullability: the nine `platform.loan`
columns a person supplies, plus `variable_subtype`, `other_variable_rate_type` and
`refinancing_date` from the one-to-one `platform.mortgage_loan` row, which only a
`realkredit` loan has — so every other loan reports three nulls instead of dropping out.
The frontend does not collect every field yet, but the read model keeps them for that
planned onboarding work. `created_at`, `updated_at` and the deletion columns are absent,
because they are table bookkeeping the caller has no use for. `monthly_payment` is absent
because the person does not supply it: the onboarding calculation writes it, and nothing reads
it yet ([onboarding](onboarding.md#the-calculation-step)).

`InterestRate` is defined as the rate in percent: interest plus any contribution (bidrag). Nothing
checks that, and the web form labels the field "Rente (%)", so a bare interest rate can arrive. The
dashboard's weighted average and the calculator's current payment read whatever was entered. Loans
are only ever soft-deleted, except with a whole case: an abandoned signup's delete and the unclaimed
case purge (D192) hard-delete them. `save_onboarding_loans` marks every loan a person already had with
`deleted_at` before it writes the submitted set, and revives a resubmitted id, so a superseded loan
leaves this list by policy and never by `delete`.

`RemainingDebt` and `InterestRate` are `decimal?`, which is what `numeric(12,2)` and
`numeric(10,4)` are, and they stay `decimal` through the private row record and out of the
port. Readers that serialize do so as a JSON number (`z.number()`). Casting to
`double` here would hand every future consumer a rounding it did not ask for. Only the
amounts stay `decimal`: `refinancing_date` is narrowed here, by a `DateOnly.FromDateTime`
truncation to a UTC calendar day.

## Ordering

The list is ordered by `created_at` then by `id`, and the tie-break is load-bearing:
`save_onboarding_loans` writes a person's whole set in one transaction, so every row shares
one `now()` and `created_at` alone orders nothing.

## Worth knowing

- **The two `where` predicates are redundant with the policy, which is what actually
  excludes a row.** `loan: select own` opens with `deleted_at is null` and restricts to the
  caller's own rows, and this read runs as `authenticated`, so the policy drops both classes
  of row whether the query mentions them or not. Deleting `DeletedAt == null` fails none of
  the tests here, and only `Cannot_reach_a_stranger_the_predicate_points_at`, which aims the
  person filter at someone else, tells the policy apart from the query. The predicates are
  kept for the day something reads this table in a privileged scope, where no policy applies
  at all.
