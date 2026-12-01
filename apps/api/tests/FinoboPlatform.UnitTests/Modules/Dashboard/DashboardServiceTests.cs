using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Dashboard;
using FinoboPlatform.Core.Modules.Dashboard.Interfaces;
using FinoboPlatform.Core.Modules.Loans;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Dashboard;

/// <summary>
/// The dashboard service: an absent person row is not a failed read, which would send a caller
/// back to onboarding whenever the database refused, and loans are read only once the row exists.
/// </summary>
public sealed class DashboardServiceTests
{
    private static readonly Guid Caller = Guid.Parse("2c7a4e90-3f61-4d2a-9b18-5e0c7a63f412");

    private static readonly Guid LoanId = Guid.Parse("5f0f6b18-1a2c-4f47-9c1e-0b2d7a3e9c41");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Answers_a_snapshot_of_the_rows_it_read()
    {
        var goalsAndValuations = ValuedAt(2_000_000);
        var loanRepository = LoanRepositoryOf(ScriptedLoanRepository.Owing(LoanId, 1_000_000m, 4m));

        var snapshot = await new DashboardService(DashboardRepositoryOf(goalsAndValuations), loanRepository)
            .GetDashboardAsync(Caller, Cancellation);

        Assert.Same(goalsAndValuations, snapshot.GoalsAndValuations);
        Assert.Equal(LoanId, Assert.Single(snapshot.Loans).Id);
        Assert.Equal(new DashboardStatistics(1_000_000m, 4m, 2_000_000m, 0.5m), snapshot.Statistics);
    }

    [Fact]
    public async Task Asks_the_loan_repository_about_the_caller_it_was_given()
    {
        var loanRepository = LoanRepositoryOf(ScriptedLoanRepository.Owing(LoanId, 1_000_000m, 4m));

        await new DashboardService(DashboardRepositoryOf(ValuedAt(2_000_000)), loanRepository)
            .GetDashboardAsync(Caller, Cancellation);

        Assert.Equal([Caller], loanRepository.AskedAbout);
    }

    [Fact]
    public async Task A_person_with_nothing_recorded_gets_an_answer_rather_than_a_refusal()
    {
        var snapshot = await new DashboardService(DashboardRepositoryOf(new DashboardGoalsAndValuations([], [])), LoanRepositoryOf())
            .GetDashboardAsync(Caller, Cancellation);

        Assert.Empty(snapshot.Loans);
        Assert.Empty(snapshot.GoalsAndValuations.Goals);
        Assert.Empty(snapshot.GoalsAndValuations.Valuations);
        Assert.Equal(new DashboardStatistics(null, null, null, null), snapshot.Statistics);
    }

    [Fact]
    public async Task A_caller_with_no_person_row_is_sent_back_to_onboarding_without_a_loan_read()
    {
        var loanRepository = LoanRepositoryOf(ScriptedLoanRepository.Owing(LoanId, 1_000_000m, 4m));

        var refused = await Assert.ThrowsAsync<NotFoundException>(
            () => new DashboardService(DashboardRepositoryOf(null), loanRepository).GetDashboardAsync(Caller, Cancellation));

        Assert.Equal(AuthMessages.PersonNotFound, refused.Message);
        Assert.Empty(loanRepository.AskedAbout);
    }

    [Fact]
    public async Task A_refused_goal_and_valuation_read_reaches_the_caller_as_the_failure_it_was()
    {
        var dashboardRepository = new ScriptedDashboardRepository
        {
            Failure = new InternalErrorException(DashboardMessages.ReadFailed),
        };

        var failed = await Assert.ThrowsAsync<InternalErrorException>(
            () => new DashboardService(dashboardRepository, LoanRepositoryOf()).GetDashboardAsync(Caller, Cancellation));

        Assert.Equal(DashboardMessages.ReadFailed, failed.Message);
    }

    [Fact]
    public async Task A_refused_loan_read_reaches_the_caller_rather_than_reading_as_no_loans()
    {
        var loanRepository = new ScriptedLoanRepository { Failure = new InternalErrorException(LoanMessages.ReadFailed) };

        var failed = await Assert.ThrowsAsync<InternalErrorException>(
            () => new DashboardService(DashboardRepositoryOf(ValuedAt(2_000_000)), loanRepository)
                .GetDashboardAsync(Caller, Cancellation));

        Assert.Equal(LoanMessages.ReadFailed, failed.Message);
    }

    private static DashboardGoalsAndValuations ValuedAt(decimal value) =>
        new(
            [],
            [
                new PropertyValuation(
                    Guid.NewGuid(),
                    new DateTime(2026, 6, 15, 9, 0, 0, DateTimeKind.Utc),
                    value,
                    "manual"),
            ]);

    private static ScriptedLoanRepository LoanRepositoryOf(params Loan[] loans) => new() { Loans = loans };

    private static ScriptedDashboardRepository DashboardRepositoryOf(DashboardGoalsAndValuations? goalsAndValuations) =>
        new() { GoalsAndValuations = goalsAndValuations };

    /// <summary>Answers whatever a test told it to, so the service is the only subject.</summary>
    private sealed class ScriptedDashboardRepository : IDashboardRepository
    {
        /// <summary>What the read answers with. Null is "no person row".</summary>
        internal DashboardGoalsAndValuations? GoalsAndValuations { get; init; }

        /// <summary>Thrown instead of answering, for the refused-read case.</summary>
        internal Exception? Failure { get; init; }

        /// <summary>Answers <see cref="GoalsAndValuations"/>, or fails with <see cref="Failure"/>.</summary>
        public Task<DashboardGoalsAndValuations?> FindGoalsAndValuationsAsync(
            Guid authUserId,
            CancellationToken cancellationToken) =>
            Failure is null
                ? Task.FromResult(GoalsAndValuations)
                : Task.FromException<DashboardGoalsAndValuations?>(Failure);
    }
}
