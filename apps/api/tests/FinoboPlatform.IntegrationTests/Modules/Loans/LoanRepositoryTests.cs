using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Loans;
using FinoboPlatform.Core.Modules.Loans.Interfaces;
using FinoboPlatform.Infrastructure.Persistence;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Loans;

/// <summary>
/// The loan repository's read against real Postgres. Both <c>where</c> predicates repeat
/// <c>loan: select own</c>, so <see cref="Cannot_reach_a_stranger_the_predicate_points_at"/> tells the
/// policy apart from the query. See <c>docs/api/modules/loans.md</c>.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class LoanRepositoryTests(PlatformDatabaseFixture database)
{
    /// <summary>Postgres's refusal of a table the current role may not read.</summary>
    private const string InsufficientPrivilege = "42501";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reads_the_realkredit_loan_with_its_figures_and_its_mortgage_detail()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        var loans = await LoansOfAsync(subject.AuthUserId);

        Assert.Equal(subject.LoanIds.Order(), loans.Select(loan => loan.Id).Order());
        Assert.Equal(
            new Loan
            {
                Id = subject.MortgageLoanId,
                PropertyId = subject.PropertyId,
                Category = "realkredit",
                RateType = "variabel",
                InterestRate = 3.5m,
                RemainingTermYears = 20,
                RemainingDebt = 1_250_000m,
                Repayment = null,
                Note = null,
                VariableSubtype = "f5",
                OtherVariableRateType = null,
                RefinancingDate = null,
            },
            loans.Single(loan => loan.Id == subject.MortgageLoanId));
    }

    [Fact]
    public async Task Reads_the_banklaan_with_every_mortgage_field_null()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        var loans = await LoansOfAsync(subject.AuthUserId);

        Assert.Equal(
            new Loan
            {
                Id = subject.BankLoanId,
                PropertyId = subject.PropertyId,
                Category = "banklaan",
                RateType = "fast",
                InterestRate = 6.0m,
                RemainingTermYears = 8,
                RemainingDebt = 300_000m,
                Repayment = null,
                Note = null,
                VariableSubtype = null,
                OtherVariableRateType = null,
                RefinancingDate = null,
            },
            loans.Single(loan => loan.Id == subject.BankLoanId));
    }

    [Fact]
    public async Task Narrows_a_stored_refinancing_timestamp_to_the_calendar_day()
    {
        var subject = await database.NewSubjectAsync(Cancellation);
        await SetRefinancingDateAsync(subject.MortgageLoanId, new DateTime(2027, 4, 1, 0, 0, 0, DateTimeKind.Utc));

        var loans = await LoansOfAsync(subject.AuthUserId);

        Assert.Equal(
            new DateOnly(2027, 4, 1),
            loans.Single(loan => loan.Id == subject.MortgageLoanId).RefinancingDate);
        Assert.Null(loans.Single(loan => loan.Id == subject.BankLoanId).RefinancingDate);
    }

    [Fact]
    public async Task Reads_the_loans_oldest_first()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        await BackdateLoanAsync(subject.BankLoanId, DateTime.UtcNow.AddYears(-1));
        var loans = await LoansOfAsync(subject.AuthUserId);

        Assert.Equal([subject.BankLoanId, subject.MortgageLoanId], loans.Select(loan => loan.Id));
    }

    [Fact]
    public async Task A_soft_deleted_loan_drops_out()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        var before = await LoansOfAsync(subject.AuthUserId);
        await SoftDeleteLoanAsync(subject.BankLoanId);
        var after = await LoansOfAsync(subject.AuthUserId);

        Assert.Equal(2, before.Count);
        Assert.Equal(subject.MortgageLoanId, Assert.Single(after).Id);
    }

    [Fact]
    public async Task Reads_only_the_callers_own_loans()
    {
        var subjects = await database.NewSubjectsAsync(2, Cancellation);

        var second = await LoansOfAsync(subjects[1].AuthUserId);

        Assert.Equal(subjects[1].LoanIds.Order(), second.Select(loan => loan.Id).Order());
        Assert.DoesNotContain(subjects[0].MortgageLoanId, second.Select(loan => loan.Id));
    }

    [Fact]
    public async Task Cannot_reach_a_stranger_the_predicate_points_at()
    {
        var subjects = await database.NewSubjectsAsync(2, Cancellation);
        var caller = subjects[0];

        var own = await MisdirectedReadAsync(caller.AuthUserId, caller.PersonId);
        var reached = await MisdirectedReadAsync(caller.AuthUserId, subjects[1].PersonId);

        Assert.Equal(caller.LoanIds.Order(), own.Select(loan => loan.Id).Order());
        Assert.Empty(reached);
    }

    [Fact]
    public async Task A_caller_with_no_person_row_reads_as_no_loans()
    {
        Assert.Empty(await LoansOfAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task A_refused_read_raises_rather_than_reading_as_no_loans()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        var failure = await database.WithoutSelectAsync(
            "platform.loan",
            "authenticated",
            () => Assert.ThrowsAsync<InternalErrorException>(() => LoansOfAsync(subject.AuthUserId)));

        Assert.Equal(LoanMessages.ReadFailed, failure.Message);
        Assert.Equal(InsufficientPrivilege, Assert.IsType<PostgresException>(failure.InnerException).SqlState);
        Assert.Equal(2, (await LoansOfAsync(subject.AuthUserId)).Count);
    }

    [Fact]
    public async Task A_person_with_no_loans_reads_as_empty_rather_than_as_missing()
    {
        var person = await database.NewPersonAsync(Cancellation);

        Assert.Empty(await LoansOfAsync(person.AuthUserId));
    }

    /// <summary>
    /// Outside any RLS scope, because the repository opens its own: a caller already holding
    /// one would be asking EF for a second transaction on the same context.
    /// </summary>
    private async Task<IReadOnlyList<Loan>> LoansOfAsync(Guid authUserId)
    {
        await using var services = database.Scope();

        return await services.ServiceProvider
            .GetRequiredService<ILoanRepository>()
            .ListForCallerAsync(authUserId, Cancellation);
    }

    /// <summary>
    /// <see cref="LoansOfAsync"/> with the person lookup replaced, so the query filters on
    /// <paramref name="personId"/> in <paramref name="authUserId"/>'s scope. Its own container, still as
    /// <c>finobo_app</c>, because the substitution has to precede construction.
    /// </summary>
    private async Task<IReadOnlyList<Loan>> MisdirectedReadAsync(Guid authUserId, Guid personId)
    {
        await using var provider = new ServiceCollection()
            .AddLogging()
            .AddPlatformPersistence(database.ApplicationConnectionString, ScopeTripwire.Disarmed)
            .AddScoped<IPersonDirectory>(_ => new FixedPersonDirectory(personId))
            .BuildServiceProvider();
        await using var services = provider.CreateAsyncScope();

        return await services.ServiceProvider
            .GetRequiredService<ILoanRepository>()
            .ListForCallerAsync(authUserId, Cancellation);
    }

    /// <summary>
    /// Moves one loan's <c>created_at</c> back, because the seeded pair is written in one
    /// transaction and therefore shares a <c>now()</c> that orders neither of them.
    /// </summary>
    private Task BackdateLoanAsync(Guid loanId, DateTime createdAt) =>
        database.ModifyAsServiceRole(
            async context => (await context.Loans.SingleAsync(loan => loan.Id == loanId, Cancellation))
                .CreatedAt = createdAt,
            Cancellation);

    private Task SoftDeleteLoanAsync(Guid loanId) =>
        database.ModifyAsServiceRole(
            async context => (await context.Loans.SingleAsync(loan => loan.Id == loanId, Cancellation))
                .DeletedAt = DateTime.UtcNow,
            Cancellation);

    /// <summary>
    /// Writes a refinancing timestamp on one mortgage, because the seed leaves the column null
    /// and a null cannot tell the narrowing apart from passing the value straight through.
    /// </summary>
    private Task SetRefinancingDateAsync(Guid loanId, DateTime refinancingDate) =>
        database.ModifyAsServiceRole(
            async context => (await context.MortgageLoans.SingleAsync(row => row.LoanId == loanId, Cancellation))
                .RefinancingDate = refinancingDate,
            Cancellation);

    /// <summary>Names one person, whoever asks and whatever scope it is asked in.</summary>
    private sealed class FixedPersonDirectory(Guid personId) : IPersonDirectory
    {
        public Task<Guid?> FindPersonIdAsync(Guid authUserId, CancellationToken cancellationToken) =>
            Task.FromResult<Guid?>(personId);
    }
}
