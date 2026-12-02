using FinoboPlatform.Infrastructure.Persistence;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Persistence;

/// <summary>
/// Proves the harness itself: the container up, every migration applied from an
/// empty database, and the tests running as a role that owns nothing.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class PlatformHarnessTests(PlatformDatabaseFixture database, ITestOutputHelper output)
{
    /// <summary>
    /// The base tables plus the <c>consent</c> view. A count rather than a spot check: a
    /// migration that silently failed halfway would still leave <c>person</c> present.
    /// </summary>
    private const int PlatformRelationCount = 21;

    [Fact]
    public async Task Every_migration_applies_to_a_freshly_raised_database()
    {
        output.WriteLine($"Harness startup: {database.StartupDuration.TotalSeconds:F2} s");

        var relations = await database.QueryAsServiceRole(
            services => Scalars(services.Context(), """
                select table_name::text as "Value"
                  from information_schema.tables
                 where table_schema = 'platform'
                """));

        Assert.Equal(PlatformRelationCount, relations.Count);
        Assert.Contains("property_enrichment_cache", relations);
        Assert.Contains("consent_policy_version", relations);
        Assert.Contains("consent", relations);
        Assert.Contains("household", relations);
    }

    [Fact]
    public async Task The_replay_drops_the_identity_table_and_keeps_the_function_every_policy_reads()
    {
        var surviving = await database.QueryAsServiceRole(
            services => Scalars(services.Context(), """
                select name as "Value"
                  from (values
                         ('auth.users', to_regclass('auth.users') is not null),
                         ('auth.uid', to_regproc('auth.uid') is not null)) as objects(name, present)
                 where present
                """));

        string[] expected = ["auth.uid"];
        Assert.Equal(expected, surviving);
    }

    [Fact]
    public async Task Backend_scope_logs_in_as_finobo_app_and_assumes_service_role()
    {
        var identity = await database.QueryAsServiceRole(
            services => IdentityOf(services.Context()));

        Assert.Equal("service_role", identity.CurrentUser);

        // The login role is the subject. A test connected as the container's superuser
        // would satisfy every policy and every column grant by accident.
        Assert.Equal(database.ApplicationLogin, identity.SessionUser);
    }

    [Fact]
    public async Task User_scope_logs_in_as_finobo_app_and_assumes_authenticated()
    {
        var identity = await database.QueryAsAuthenticated(
            Guid.Empty,
            services => IdentityOf(services.Context()),
            TestContext.Current.CancellationToken);

        Assert.Equal("authenticated", identity.CurrentUser);
        Assert.Equal(database.ApplicationLogin, identity.SessionUser);
    }

    [Fact]
    public async Task A_seeded_subject_owns_every_row_it_hands_out_an_id_for()
    {
        var subject = await database.NewSubjectAsync(TestContext.Current.CancellationToken);

        var missing = await database.QueryAsServiceRole(
            services => MissingRowsOf(services.Context(), subject));

        Assert.Empty(missing);

        // The claim BankLoanId is handed over on: it is the only unoccupied
        // target a subject can offer for `mortgage_loan: insert own`.
        var bankLoanDetail = await database.QueryAsServiceRole(
            services => services.Context().MortgageLoans
                .AnyAsync(row => row.LoanId == subject.BankLoanId, TestContext.Current.CancellationToken));

        Assert.False(bankLoanDetail);
    }

    private static async Task<IReadOnlyList<string>> MissingRowsOf(
        PlatformDbContext context,
        PlatformSubject subject)
    {
        var missing = new List<string>();

        await RecordIfMissing(missing, "person", context.People.Where(row => row.Id == subject.PersonId));
        await RecordIfMissing(missing, "consent_event", context.ConsentEvents.Where(row => row.Id == subject.ConsentEventId));
        await RecordIfMissing(missing, "property", context.Properties.Where(row => row.Id == subject.PropertyId));
        await RecordIfMissing(missing, "property_value", context.PropertyValues.Where(row => row.Id == subject.PropertyValueId));
        await RecordIfMissing(missing, "property_person", context.Properties
            .Where(row => row.Id == subject.PropertyId && row.People.Any(link => link.Id == subject.PersonId)));
        await RecordIfMissing(missing, "loan (realkredit)", context.Loans.Where(row => row.Id == subject.MortgageLoanId));
        await RecordIfMissing(missing, "loan (banklaan)", context.Loans.Where(row => row.Id == subject.BankLoanId));
        await RecordIfMissing(missing, "loan_person", context.Loans
            .Where(row => row.Id == subject.MortgageLoanId && row.People.Any(link => link.Id == subject.PersonId)));
        await RecordIfMissing(missing, "mortgage_loan", context.MortgageLoans.Where(row => row.LoanId == subject.MortgageLoanId));
        await RecordIfMissing(missing, "goal", context.Goals.Where(row => row.Id == subject.GoalId));
        await RecordIfMissing(missing, "calculator_run", context.CalculatorRuns.Where(row => row.Id == subject.CalculatorAuditId));
        await RecordIfMissing(missing, "calculator_audit", context.CalculatorAudits.Where(row => row.RunId == subject.CalculatorAuditId));
        await RecordIfMissing(missing, "calculator_result_refinancing", context.CalculatorResultRefinancings
            .Where(row => row.RunId == subject.CalculatorAuditId));

        return missing;
    }

    private static async Task RecordIfMissing<T>(List<string> missing, string table, IQueryable<T> rows)
    {
        if (!await rows.AnyAsync(TestContext.Current.CancellationToken))
        {
            missing.Add(table);
        }
    }

    private static async Task<SessionIdentity> IdentityOf(PlatformDbContext context)
    {
        var currentUser = await Scalar(context, """select current_user::text as "Value" """);
        var sessionUser = await Scalar(context, """select session_user::text as "Value" """);

        return new SessionIdentity(currentUser, sessionUser);
    }

    private static Task<string> Scalar(PlatformDbContext context, string sql) =>
        context.Database
            .SqlQueryRaw<string>(sql)
            .SingleAsync(TestContext.Current.CancellationToken);

    private static async Task<IReadOnlyList<string>> Scalars(PlatformDbContext context, string sql) =>
        await context.Database
            .SqlQueryRaw<string>(sql)
            .ToListAsync(TestContext.Current.CancellationToken);

    private sealed record SessionIdentity(string CurrentUser, string SessionUser);
}
