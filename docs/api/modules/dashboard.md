# dashboard

The landing page's figures: one endpoint, and the only module here whose shape was worked out
from the tables rather than from a specification (D88).

```mermaid
flowchart TD
    Req(("GET /dashboard")) --> Guards["Authenticated policy"]
    Guards -- "no token" --> U401["401 unauthorized"]
    Guards --> Scope["DashboardRepository, caller's own scope"]
    Scope --> Person["PersonDirectory"]
    Person -- "no row" --> Miss["404, start an onboarding session first"]
    Person --> Rows["goals and property valuations"]
    Scope -- "refused" --> E500["500 internal_error, SQLSTATE logged"]
    Rows --> Loans["ILoanRepository, a second caller scope"]
    Loans -- "refused" --> E500
    Loans --> Stats["DashboardStatistics.Of: four figures, or nulls"]
    Stats --> Ok(("200"))
```

The answer is four figures, the per-loan breakdown, the person's goals, and the whole
`platform.property_value` log as the trend series. That table has no unique key and
`authenticated` may insert into it, so it is the only real time series in the database; a
customer fresh out of onboarding has one point in it. Three groups are left out because nothing
backs them (D88): advisory cases (no such table), every `changePct` (no snapshot store), and
savings, monthly payment, free equity and debt reduction, which the
[refinancing calculator](calculators.md) computes per run but the dashboard does not read.

`DashboardStatistics.Of` is a pure function of the caller's loans and valuations, so the rules
below are tested without a database and the repository owns none of them.

| Figure | Null when | Because |
| --- | --- | --- |
| `total_debt` | the caller has no loan rows | 0 means "you owe nothing on record"; null means "no loans on record" |
| `avg_interest_rate` | no loan has both a positive debt and a rate | weighted by debt, so a rate without debt has no weight. A loan's rate is defined as interest plus any contribution, but nothing checks it and the web form labels the field "Rente (%)", so a customer can enter the bare interest rate and the average is then interest-only |
| `property_value` | there is no valuation row | the newest row wins |
| `ltv` | either side is missing, or the valuation is zero or less | the figures are `decimal`, and a non-positive valuation has no meaning as a divisor |

**Three answers, told apart on purpose.** No person row is the funnel's 404. A person with
nothing recorded is a 200 with three empty arrays and four nulls. A refused read is a 500 with
the SQLSTATE logged. Collapsing the last into the 404 would tell every caller to restart
onboarding during an outage, as a 4xx that never reaches Sentry.

## The scopes are the security boundary

`person`, `loan`, `mortgage_loan`, `property`, `property_value` and `goal` each have a
`select own` policy, and the dashboard reads all of them as `authenticated`. It opens two scopes
in turn: `DashboardRepository` for the goals and valuations, then `ILoanRepository` for the loans.
A `Core` port opens its own scope and cannot join one its caller already closed, so two
transactions is the price of reading loans through their one owner
([`loans.md`](loans.md)) rather than adding a privileged read. The goals and valuations come
first, so a caller with no person row gets the 404 before any loan query runs.

The person filters and the goal `deleted_at` predicate repeat what the policies already do. What
tells the policy apart from the query is
`DashboardRepositoryTests.Cannot_reach_a_stranger_the_predicate_points_at`, which aims the
predicates at another person and still reads nothing. They are kept for a future backend-scoped
read. The valuation read's `property.deleted_at` predicate is the exception and is
load-bearing, because `property_value`'s own policy checks the property link and not
`property_value.deleted_at` — the table carries no such column.

## Worth knowing

- Numbers cross the wire as numbers, never `"124.500 kr."` or `"3,75 %"`: the locale is the
  client's to know, so `apps/web` formats.
- `refinancing_date` is a calendar date, present only on a `realkredit` loan, the one kind with a
  `platform.mortgage_loan` row. Money and rates stay `decimal` from column to wire.
- `kind` and `category` are open strings, so a value a migration adds reaches the client instead
  of failing to parse.
- Loans, goals and valuations are ordered by `created_at` then `id`. The onboarding writes give a
  person's whole set one `now()`, so `created_at` alone would reshuffle the list between loads.
- There is no rate limit: the endpoint takes no parameters, and the session decides the subject.
