using System.Text.Json;
using FinoboPlatform.Calculator.Refinancing;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Calculator.Refinancing.Summary;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.Modules.Calculators.Interfaces;
using FinoboPlatform.Core.Modules.Calculators.Refinancing;
using FinoboPlatform.Core.Modules.Onboarding.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding.Recall;
using FinoboPlatform.Infrastructure.Persistence.Rpc;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Calculators;

/// <summary>
/// The calculator module's database calls against real Postgres: the two scopes, the SQLSTATE whitelist,
/// and a real <c>detail</c> carrying row values that must never reach a log or Sentry.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class CalculatorRepositoryTests(PlatformDatabaseFixture database)
{
    /// <summary>Postgres's foreign-key violation.</summary>
    private const string ForeignKeyViolation = "23503";

    /// <summary>
    /// What Npgsql substitutes for <c>PostgresException.Detail</c> while
    /// <c>Include Error Detail</c> is off, which is its default and this codebase's.
    /// </summary>
    private const string RedactedByNpgsql = "Detail redacted as it may contain sensitive data.";

    // The spec's example 1 loans on an AVM; what the repository stores does not depend on how it was worked out.
    private static readonly PropertyInput ExampleOneProperty = new(4_000_000m, ValueSource.Avm, 5000);

    private static readonly ZoneUplifts NoUplift = new(0m, 0m, []);

    private static readonly ExistingLoan[] ExampleOneLoans =
    [
        new(LoanCategory.Mortgage, RateType.Fixed, Repayment.Amortising, 5m, 25, 1_800_000m),
        new(LoanCategory.Mortgage, RateType.Variable, Repayment.InterestOnly, 4.2m, 20, 400_000m),
        new(LoanCategory.BankLoan, RateType.Variable, Repayment.Amortising, 7.5m, 10, 250_000m),
    ];

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_stored_run_leaves_an_audit_and_its_figures()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        var outcome = await PersistAsync(subject.PersonId, RunOver(subject.LoanIds));

        Assert.True(outcome.IsPersisted);
        Assert.Equal(
            new StoredRun(CalculatorKeys.Refinancing, HasAudit: true, HasFigures: true),
            await NewestRunOfAsync(subject.PersonId));
    }

    // A sent loan has no platform.loan row, so its audit records it without an id.
    [Fact]
    public async Task A_run_over_sent_loans_leaves_an_audit_with_null_loan_ids_and_its_figures()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        var outcome = await PersistAsync(subject.PersonId, SentRun());

        Assert.True(outcome.IsPersisted);
        Assert.Equal(new Guid?[ExampleOneLoans.Length], await AuditedLoanIdsAsync(subject.PersonId));
        Assert.Equal(
            new StoredRun(CalculatorKeys.Refinancing, HasAudit: true, HasFigures: true),
            await NewestRunOfAsync(subject.PersonId));
    }

    [Fact]
    public async Task A_refused_store_is_reported_rather_than_thrown_and_writes_nothing()
    {
        var subject = await database.NewSubjectAsync(Cancellation);
        var unknownPerson = Guid.NewGuid();

        var outcome = await PersistAsync(unknownPerson, RunOver(subject.LoanIds));

        Assert.False(outcome.IsPersisted);
        Assert.Equal(ForeignKeyViolation, outcome.Failure?.ErrorCode);
        Assert.Equal(0, await RunCountOfAsync(unknownPerson));
    }

    [Fact]
    public async Task A_refusal_reports_the_whitelisted_fields_and_no_row_values()
    {
        var subject = await database.NewSubjectAsync(Cancellation);
        var unknownPerson = Guid.NewGuid();

        var raw = await Assert.ThrowsAsync<PostgresException>(
            () => RawRunAsync(unknownPerson, RunOver(subject.LoanIds)));
        var outcome = await PersistAsync(unknownPerson, RunOver(subject.LoanIds));

        Assert.StartsWith(RedactedByNpgsql, raw.Detail, StringComparison.Ordinal);

        Assert.Equal(ForeignKeyViolation, outcome.Failure?.ErrorCode);
        Assert.Contains("calculator_run", outcome.Failure?.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(
            unknownPerson.ToString(),
            $"{outcome.Failure?.ErrorCode} {outcome.Failure?.Message} {outcome.Failure?.Hint}",
            StringComparison.Ordinal);
    }

    // The summary is another run's on purpose, so a recall that read the audit instead would show the run's figures.
    [Fact]
    public async Task Recall_serves_the_typed_rows_and_not_the_audit_beside_them()
    {
        var subject = await database.NewSubjectAsync(Cancellation);
        var run = RunOver(subject.LoanIds);
        var disagreeing = run with { Summary = RefinancingSummary.Of(Calculate(ExampleOneLoans[1..], postcode: 4672)) };

        await PersistAsync(subject.PersonId, disagreeing, CalculatorKeys.Onboarding);
        var served = (await RecalledAsync(subject.AuthUserId))?.Figures;

        Assert.Equal(disagreeing.Figures, served);
        Assert.NotEqual(run.Figures, served);
    }

    [Fact]
    public async Task Resolves_the_callers_person_and_nothing_for_a_caller_with_none()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        Assert.Equal(subject.PersonId, await FindPersonIdAsync(subject.AuthUserId));
        Assert.Null(await FindPersonIdAsync(Guid.NewGuid()));
    }

    private static RefinancingResult Calculate(IReadOnlyList<ExistingLoan> loans, int postcode) =>
        new RefinancingCalculationBuilder(
                new PropertyInput(ExampleOneProperty.Value, ExampleOneProperty.ValueSource, postcode),
                loans,
                new MarketAssumptions(4m, 80m, new BondPriceTable([]), MarketSource.Configured),
                NoUplift)
            .Build()
            .Calculate();

    /// <summary>A run over the first of example 1's loans, one per id.</summary>
    private static CalculatedRun RunOver(IReadOnlyList<Guid> loanIds) => Run(loanIds, ExampleOneLoans[..loanIds.Count]);

    /// <summary>A run over example 1's loans as a caller sent them, with no stored loan behind any of them.</summary>
    private static CalculatedRun SentRun() => Run(loanIds: [], ExampleOneLoans);

    private static CalculatedRun Run(IReadOnlyList<Guid> loanIds, IReadOnlyList<ExistingLoan> loans) =>
        CalculatedRun.Of(
            loanIds,
            new RefinancingOutcome.Calculated(ExampleOneProperty, loans, [], Calculate(loans, ExampleOneProperty.Postcode)));

    /// <summary>
    /// Outside any RLS scope, because the repository opens its own: a caller already holding one
    /// would be asking EF for a second transaction on the same context.
    /// </summary>
    private async Task<T> RepositoryAsync<T>(Func<ICalculatorRepository, Task<T>> work)
    {
        await using var services = database.Scope();

        return await work(services.ServiceProvider.GetRequiredService<ICalculatorRepository>());
    }

    private Task<Guid?> FindPersonIdAsync(Guid authUserId) =>
        RepositoryAsync(repository => repository.FindPersonIdAsync(authUserId, Cancellation));

    private Task<CalculatorRunOutcome> PersistAsync(
        Guid personId,
        CalculatedRun run,
        string calculatorKey = CalculatorKeys.Refinancing) =>
        RepositoryAsync(repository => repository.PersistRunAsync(personId, calculatorKey, run, Cancellation));

    private async Task<OnboardingRecall?> RecalledAsync(Guid authUserId)
    {
        await using var services = database.Scope();

        return await services.ServiceProvider
            .GetRequiredService<IOnboardingRecallRepository>()
            .FindRecallAsync(authUserId, Cancellation);
    }

    /// <summary>
    /// The same refusal the repository absorbs, raised through the RPC so the exception
    /// itself can be inspected.
    /// </summary>
    private Task<Guid> RawRunAsync(Guid personId, CalculatedRun run) =>
        database.QueryAsServiceRole(services => services.GetRequiredService<CalculatorRpc>().CreateCalculatorRun(
            personId,
            CalculatorKeys.Refinancing,
            CalculatorRows.Write(run),
            Cancellation));

    /// <summary>The loan ids the person's newest refinancing run audited, in the order it took the loans.</summary>
    private async Task<IReadOnlyList<Guid?>> AuditedLoanIdsAsync(Guid personId)
    {
        var (_, input) = await database.NewestAuditAsync(personId, CalculatorKeys.Refinancing, Cancellation);
        using var audit = JsonDocument.Parse(input);

        return [.. audit.RootElement.GetProperty("loans").EnumerateArray().Select(loan => LoanIdOf(loan.GetProperty("loanId")))];
    }

    private static Guid? LoanIdOf(JsonElement loanId) => loanId.ValueKind == JsonValueKind.Null ? null : loanId.GetGuid();

    private Task<int> RunCountOfAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().CalculatorRuns
            .CountAsync(run => run.PersonId == personId, Cancellation));

    private Task<StoredRun?> NewestRunOfAsync(Guid personId) =>
        database.QueryAsServiceRole(services => services.Context().CalculatorRuns
            .AsNoTracking()
            .Where(run => run.PersonId == personId)
            .OrderByDescending(run => run.CreatedAt)
            .Select(run => new StoredRun(
                run.CalculatorKey,
                run.CalculatorAudit != null,
                run.CalculatorResultRefinancing != null))
            .FirstOrDefaultAsync(Cancellation));

    /// <summary>
    /// A run and what hangs off it, read as one: a run missing any part is the anomaly this write
    /// exists to prevent.
    /// </summary>
    private sealed record StoredRun(string CalculatorKey, bool HasAudit, bool HasFigures);
}
