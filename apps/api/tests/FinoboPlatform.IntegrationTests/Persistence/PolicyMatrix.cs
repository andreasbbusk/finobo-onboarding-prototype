using FinoboPlatform.Infrastructure.Persistence;
using FinoboPlatform.Infrastructure.Persistence.Entities;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;

namespace FinoboPlatform.IntegrationTests.Persistence;

/// <summary>How many of one subject's rows a reader can see in the table a policy guards.</summary>
internal delegate Task<int> CountSubjectRows(
    PlatformDbContext db,
    PlatformSubject subject,
    CancellationToken cancellationToken);

/// <summary>
/// Writes <c>marker</c> into the one column a policy's table offers, on the row the subject
/// owns, and answers with the number of rows the statement changed.
/// </summary>
internal delegate Task<int> WriteMarkerToSubjectRow(
    PlatformDbContext db,
    PlatformSubject subject,
    string marker,
    CancellationToken cancellationToken);

/// <summary>Reads that same column back, so a write can be checked outside the policy.</summary>
internal delegate Task<string?> ReadMarkerFromSubjectRow(
    PlatformDbContext db,
    PlatformSubject subject,
    CancellationToken cancellationToken);

/// <summary>Inserts a row whose policy predicate resolves to the given subject.</summary>
internal delegate Task InsertRowOwnedBySubject(
    PlatformDbContext db,
    PlatformSubject subject,
    CancellationToken cancellationToken);

/// <summary>
/// Every policy in the <c>platform</c> schema, one entry each, with what it takes to
/// exercise it against a subject's own row and against another subject's. A table rather
/// than twenty hand-rolled test methods, so a policy added to the schema later is visibly
/// missing from it, and
/// <see cref="PolicyIsolationTests.The_matrix_covers_every_policy_the_schema_declares"/>
/// makes that loud by comparing these keys — the policy names exactly as the migrations
/// spell them — against <c>pg_policies</c>.
/// </summary>
internal static class PolicyMatrix
{
    /// <summary>
    /// Distinct from the 3 100 000 the seeding writes, so counting it back counts the row this
    /// suite inserted rather than the one it was given.
    /// </summary>
    private const decimal InsertedPropertyValue = 4_242_042.42m;

    /// <summary>Any valid subtype: the insert policy rules on the row, not on this column.</summary>
    private const string InsertedVariableSubtype = "f3";

    /// <summary>
    /// Raw SQL because <c>property_person</c> is mapped as a skip navigation and has no
    /// <c>DbSet</c>; reaching it through <c>Property.People</c> would join <c>person</c> and
    /// <c>property</c> into the query and so measure three policies at once.
    /// </summary>
    private const string VisiblePropertyPersonSql =
        """
        select count(*)::int as "Value"
          from platform.property_person
         where person_id = {0}
        """;

    /// <summary>Raw SQL for the reason <see cref="VisiblePropertyPersonSql"/> is.</summary>
    private const string VisibleLoanPersonSql =
        """
        select count(*)::int as "Value"
          from platform.loan_person
         where loan_id = {0}
        """;

    /// <summary>
    /// The <c>for select</c> policies. Each subject owns exactly one row per entry, so
    /// "sees its own" is a count of 1 rather than a threshold a leak could also satisfy.
    /// </summary>
    internal static IReadOnlyDictionary<string, SelectPolicy> SelectPolicies { get; } =
        new Dictionary<string, SelectPolicy>(StringComparer.Ordinal)
        {
            ["person: select own"] =
                PerPerson((db, subject, token) => db.People.CountAsync(row => row.Id == subject.PersonId, token)),
            ["person: select household"] =
                PerPerson((db, subject, token) =>
                    db.People.CountAsync(row => row.Id == subject.HouseholdMemberPersonId, token)),
            ["household: select household"] =
                PerPerson((db, subject, token) =>
                    db.Households.CountAsync(row => row.Id == subject.HouseholdId, token)),
            ["economy: select household"] =
                PerPerson((db, subject, token) =>
                    db.Economies.CountAsync(row => row.PersonId == subject.HouseholdMemberPersonId, token)),
            ["household_invite: select household"] =
                PerPerson((db, subject, token) =>
                    db.HouseholdInvites.CountAsync(row => row.Id == subject.InviteId, token)),
            ["consent_event: select own"] =
                PerPerson((db, subject, token) =>
                    db.ConsentEvents.CountAsync(row => row.Id == subject.ConsentEventId, token)),
            ["property: select own"] =
                PerPerson((db, subject, token) => db.Properties.CountAsync(row => row.Id == subject.PropertyId, token)),
            ["property_person: select own"] =
                PerPerson((db, subject, token) => Count(db, VisiblePropertyPersonSql, subject.PersonId, token)),
            ["property_value: select own"] =
                PerPerson((db, subject, token) =>
                    db.PropertyValues.CountAsync(row => row.Id == subject.PropertyValueId, token)),
            ["loan: select own"] =
                PerPerson((db, subject, token) => db.Loans.CountAsync(row => row.Id == subject.MortgageLoanId, token)),
            ["loan_person: select own"] =
                PerPerson((db, subject, token) => Count(db, VisibleLoanPersonSql, subject.MortgageLoanId, token)),
            ["mortgage_loan: select own"] =
                PerPerson((db, subject, token) =>
                    db.MortgageLoans.CountAsync(row => row.LoanId == subject.MortgageLoanId, token)),
            ["goal: select own"] =
                PerPerson((db, subject, token) => db.Goals.CountAsync(row => row.Id == subject.GoalId, token)),
            ["calculator_run: select own"] =
                PerPerson((db, subject, token) =>
                    db.CalculatorRuns.CountAsync(row => row.Id == subject.CalculatorAuditId, token)),
            ["calculator_result_refinancing: select own"] =
                PerPerson((db, subject, token) =>
                    db.CalculatorResultRefinancings.CountAsync(row => row.RunId == subject.CalculatorAuditId, token)),
        };

    /// <summary>
    /// The four <c>for update</c> policies. The column each one writes is one the schema grants
    /// <c>authenticated</c> — for <c>person</c> that is the column-level grant, and
    /// <c>first_name</c> is inside it.
    /// </summary>
    internal static IReadOnlyDictionary<string, UpdatePolicy> UpdatePolicies { get; } =
        new Dictionary<string, UpdatePolicy>(StringComparer.Ordinal)
        {
            ["person: update own"] = new(
                (db, subject, marker, token) => db.People
                    .Where(row => row.Id == subject.PersonId)
                    .ExecuteUpdateAsync(set => set.SetProperty(row => row.FirstName, marker), token),
                (db, subject, token) => db.People
                    .Where(row => row.Id == subject.PersonId)
                    .Select(row => row.FirstName)
                    .SingleAsync(token)),
            ["property: update own"] = new(
                (db, subject, marker, token) => db.Properties
                    .Where(row => row.Id == subject.PropertyId)
                    .ExecuteUpdateAsync(set => set.SetProperty(row => row.City, marker), token),
                (db, subject, token) => db.Properties
                    .Where(row => row.Id == subject.PropertyId)
                    .Select(row => row.City)
                    .SingleAsync(token)),
            ["loan: update own"] = new(
                (db, subject, marker, token) => db.Loans
                    .Where(row => row.Id == subject.MortgageLoanId)
                    .ExecuteUpdateAsync(set => set.SetProperty(row => row.Note, marker), token),
                (db, subject, token) => db.Loans
                    .Where(row => row.Id == subject.MortgageLoanId)
                    .Select(row => row.Note)
                    .SingleAsync(token)),
            ["mortgage_loan: update own"] = new(
                (db, subject, marker, token) => db.MortgageLoans
                    .Where(row => row.LoanId == subject.MortgageLoanId)
                    .ExecuteUpdateAsync(set => set.SetProperty(row => row.OtherVariableRateType, marker), token),
                (db, subject, token) => db.MortgageLoans
                    .Where(row => row.LoanId == subject.MortgageLoanId)
                    .Select(row => row.OtherVariableRateType)
                    .SingleAsync(token)),
        };

    /// <summary>
    /// The two <c>for insert</c> policies. Both target a row the subject does not already have
    /// — a second valuation of its property, and the mortgage detail its <c>banklaan</c> lacks
    /// — so the other side is refused by the policy rather than by a primary key.
    /// </summary>
    internal static IReadOnlyDictionary<string, InsertPolicy> InsertPolicies { get; } =
        new Dictionary<string, InsertPolicy>(StringComparer.Ordinal)
        {
            ["property_value: insert own"] = new(
                (db, subject, token) =>
                {
                    db.PropertyValues.Add(new PropertyValue
                    {
                        PropertyId = subject.PropertyId,
                        Value = InsertedPropertyValue,
                        Source = "user_input",
                    });

                    return db.SaveChangesAsync(token);
                },
                (db, subject, token) => db.PropertyValues.CountAsync(
                    row => row.PropertyId == subject.PropertyId && row.Value == InsertedPropertyValue,
                    token)),
            ["mortgage_loan: insert own"] = new(
                (db, subject, token) =>
                {
                    db.MortgageLoans.Add(new MortgageLoan
                    {
                        LoanId = subject.BankLoanId,
                        VariableSubtype = InsertedVariableSubtype,
                    });

                    return db.SaveChangesAsync(token);
                },
                (db, subject, token) => db.MortgageLoans.CountAsync(
                    row => row.LoanId == subject.BankLoanId,
                    token)),
        };

    /// <summary>
    /// The backend policy on every table, spelled out rather than read from the catalogue,
    /// which would agree with any schema.
    /// </summary>
    internal static IReadOnlyList<string> BackendPolicies { get; } =
    [
        .. new[]
        {
            "auth_flow", "bank", "calculator_audit", "calculator_result_refinancing", "calculator_run",
            "consent_event", "consent_policy_version", "economy", "finobo_consultant", "goal", "household",
            "household_invite", "loan", "loan_person", "meeting_booking", "meeting_closed_day", "mortgage_loan", "person", "property",
            "property_enrichment_cache", "property_person", "property_value", "service_token",
        }.Select(BackendPolicyOn),
    ];

    /// <summary>The backend policy's name on one table.</summary>
    internal static string BackendPolicyOn(string table) => $"{table}: backend full access";

    /// <summary>
    /// Every policy this matrix covers, ordered so the comparison against <c>pg_policies</c>
    /// reads as a diff. Sorted in C# on both sides: the database's own <c>order by</c> is
    /// collation-dependent, and these names carry punctuation a locale collation weighs
    /// differently from an ordinal one.
    /// </summary>
    internal static IReadOnlyList<string> CoveredPolicyNames { get; } =
    [
        .. SelectPolicies.Keys
            .Concat(UpdatePolicies.Keys)
            .Concat(InsertPolicies.Keys)
            .Concat(BackendPolicies)
            .Order(StringComparer.Ordinal),
    ];


    /// <summary>An entry whose table is filtered per person, so another subject sees nothing.</summary>
    private static SelectPolicy PerPerson(CountSubjectRows visibleRows) => new(visibleRows);

    /// <summary>Runs one of the raw counting statements above.</summary>
    private static Task<int> Count(PlatformDbContext db, string sql, Guid id, CancellationToken cancellationToken) =>
        db.Database.SqlQueryRaw<int>(sql, id).SingleAsync(cancellationToken);

    /// <param name="VisibleRowsOf">Rows of the given subject the reader can see.</param>
    internal sealed record SelectPolicy(CountSubjectRows VisibleRowsOf);

    /// <param name="WriteMarker">Attempts the update against the given subject's row.</param>
    /// <param name="ReadMarker">Reads the written column back, for a check outside the policy.</param>
    internal sealed record UpdatePolicy(WriteMarkerToSubjectRow WriteMarker, ReadMarkerFromSubjectRow ReadMarker);

    /// <param name="InsertRow">Attempts the insert against the given subject's parent row.</param>
    /// <param name="InsertedRowsOf">Counts what that insert would have left behind.</param>
    internal sealed record InsertPolicy(InsertRowOwnedBySubject InsertRow, CountSubjectRows InsertedRowsOf);
}
