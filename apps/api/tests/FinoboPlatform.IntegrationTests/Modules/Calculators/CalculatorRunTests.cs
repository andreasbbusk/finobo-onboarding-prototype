using FinoboPlatform.Infrastructure.Persistence.Rpc;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Calculators;

/// <summary>
/// <c>platform.create_calculator_run</c>: the run, its audit and its figures are one write, since recall serves
/// the newest run's figures. The failure case pins the visible outcome, because inside a <c>PlatformScope</c> the
/// rollback is the transaction's.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class CalculatorRunTests(PlatformDatabaseFixture database)
{
    private const string CalculatorKey = "refinancing";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task One_call_writes_the_run_its_audit_and_its_figures()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        var runId = await CreateRun(subject.Person);
        var run = await RunOf(runId);

        Assert.Equal(new StoredRun(CalculatorKey, HasAudit: true, HasFigures: true), run);
    }

    // jsonb_to_record reads a key it does not find as NULL, so the not-null columns are what refuse a misspelling.
    [Theory]
    [InlineData("free_equity", "freeEquity")]
    [InlineData("loan_to_value", "loanToValue")]
    public async Task A_misspelled_figure_is_refused_and_leaves_no_run_behind(string column, string misspelling)
    {
        var subject = await database.NewSubjectAsync(Cancellation);
        var before = await RunsOf(subject.Person);
        var misspelled = CalculatorRunFixtures.Run with
        {
            RefinancingJson = CalculatorRunFixtures.FiguresJson.Replace(column, misspelling, StringComparison.Ordinal),
        };

        var refusal = await Assert.ThrowsAsync<PostgresException>(() =>
            CreateRun(subject.Person, misspelled));

        Assert.Equal(("23502", column), (refusal.SqlState, refusal.ColumnName));
        Assert.Equal(before, await RunsOf(subject.Person));
    }

    private Task<Guid> CreateRun(PlatformPerson person, CalculatorRunWrite? run = null) =>
        database.QueryAsServiceRole(services => services.GetRequiredService<CalculatorRpc>()
            .CreateCalculatorRun(person.PersonId, CalculatorKey, run ?? CalculatorRunFixtures.Run, Cancellation));

    private Task<int> RunsOf(PlatformPerson person) =>
        database.QueryAsServiceRole(services => services.Context().CalculatorRuns
            .CountAsync(row => row.PersonId == person.PersonId, Cancellation));

    private Task<StoredRun?> RunOf(Guid runId) =>
        database.QueryAsServiceRole(services => services.Context().CalculatorRuns
            .AsNoTracking()
            .Where(row => row.Id == runId)
            .Select(row => new StoredRun(
                row.CalculatorKey,
                row.CalculatorAudit != null,
                row.CalculatorResultRefinancing != null))
            .SingleOrDefaultAsync(Cancellation));

    /// <summary>
    /// A run and the results that hang off it, read as one row: a run without them is the anomaly,
    /// so they cannot be asserted apart.
    /// </summary>
    private sealed record StoredRun(string CalculatorKey, bool HasAudit, bool HasFigures);
}
