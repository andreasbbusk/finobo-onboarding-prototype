using System.Globalization;
using FinoboPlatform.Infrastructure.Persistence;
using FinoboPlatform.Infrastructure.Persistence.Rpc;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Onboarding;

/// <summary>
/// <c>platform.save_onboarding_loans</c>: a re-submit soft-deletes every superseded loan, since loans are never
/// hard-deleted, and revives a re-submitted id. Refusals are asserted by message too, since two rules raise
/// <c>42501</c>, and paired with the loans staying active.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class OnboardingLoanReplaceTests(PlatformDatabaseFixture database)
{
    private const decimal SubmittedDebt = 975_000m;

    private const string ResubmitReason = "onboarding_resubmit";

    private const string Amortising = "afdrag";

    private const string InterestOnly = "afdragsfri";

    private const string CheckViolation = "23514";

    private const decimal StoredPayment = 11_834m;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>
    /// Submitted sets the function refuses before it writes anything, each with
    /// the error that says which of its two argument guards fired.
    /// </summary>
    public static TheoryData<string, string, string> MalformedSets => new()
    {
        {
            Loans(BankLoan(id: null)),
            "22004",
            "every p_loans row must carry an id"
        },
        {
            Loans(BankLoan(Guid.Empty), BankLoan(Guid.Empty)),
            "22023",
            "p_loans must not contain duplicate ids"
        },
    };

    [Fact]
    public async Task A_resubmit_soft_deletes_every_superseded_loan_and_keeps_the_submitted_set_active()
    {
        var subject = await database.NewSubjectAsync(Cancellation);
        var replacement = Guid.NewGuid();

        await SaveLoans(subject.Person, Loans(MortgageLoan(replacement)));

        var mortgage = await LoanOf(subject.MortgageLoanId, subject.PersonId);
        var bankLoan = await LoanOf(subject.BankLoanId, subject.PersonId);
        var inserted = await LoanOf(replacement, subject.PersonId);

        Assert.Equal((true, true, ResubmitReason), (mortgage.Present, mortgage.SoftDeleted, mortgage.DeletedReason));
        Assert.Equal((true, true, ResubmitReason), (bankLoan.Present, bankLoan.SoftDeleted, bankLoan.DeletedReason));
        Assert.True(inserted.Present);
        Assert.False(inserted.SoftDeleted);
        Assert.Equal(1, inserted.LinksToTheOwner);
    }

    [Fact]
    public async Task Resubmitting_an_owned_loan_id_revives_and_updates_it_rather_than_duplicating_it()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        // Displaced first, so the revive has a soft-deleted row to revive.
        await SaveLoans(subject.Person, Loans(MortgageLoan(Guid.NewGuid())));
        var displaced = await LoanOf(subject.MortgageLoanId, subject.PersonId);

        await SaveLoans(subject.Person, Loans(MortgageLoan(subject.MortgageLoanId)));
        var revived = await LoanOf(subject.MortgageLoanId, subject.PersonId);

        Assert.True(displaced.SoftDeleted);
        Assert.True(revived.Present);
        Assert.False(revived.SoftDeleted);
        Assert.Null(revived.DeletedReason);
        Assert.Equal(SubmittedDebt, revived.RemainingDebt);
        Assert.Equal(1, revived.LinksToTheOwner);
    }

    [Fact]
    public async Task A_loan_id_belonging_to_another_person_is_refused_and_neither_set_moves()
    {
        var subjects = await database.NewSubjectsAsync(2, Cancellation);
        var owner = subjects[0];
        var caller = subjects[1];

        var refusal = await Assert.ThrowsAsync<PostgresException>(() =>
            SaveLoans(caller.Person, Loans(MortgageLoan(owner.MortgageLoanId))));

        var theirs = await LoanOf(owner.MortgageLoanId, owner.PersonId);
        var callersOwn = await LoanOf(caller.BankLoanId, caller.PersonId);

        await SaveLoans(caller.Person, Loans(MortgageLoan(caller.MortgageLoanId)));
        var accepted = await LoanOf(caller.MortgageLoanId, caller.PersonId);

        Assert.Equal("42501", refusal.SqlState);
        Assert.Equal("a supplied loan id belongs to another person", refusal.MessageText);
        Assert.False(theirs.SoftDeleted);

        // Still active, so the refused call never reached its soft delete.
        Assert.False(callersOwn.SoftDeleted);
        Assert.Equal(SubmittedDebt, accepted.RemainingDebt);
    }

    [Theory]
    [MemberData(nameof(MalformedSets))]
    public async Task A_malformed_set_is_refused_before_the_replace_deletes_anything(
        string loansJson,
        string sqlState,
        string message)
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        var refusal = await Assert.ThrowsAsync<PostgresException>(() => SaveLoans(subject.Person, loansJson));

        var mortgage = await LoanOf(subject.MortgageLoanId, subject.PersonId);
        var bankLoan = await LoanOf(subject.BankLoanId, subject.PersonId);

        Assert.Equal(sqlState, refusal.SqlState);
        Assert.Equal(message, refusal.MessageText);
        Assert.False(mortgage.SoftDeleted);
        Assert.False(bankLoan.SoftDeleted);
    }

    [Fact]
    public async Task A_submitted_repayment_profile_reaches_the_column()
    {
        var subject = await database.NewSubjectAsync(Cancellation);
        var loanId = Guid.NewGuid();

        await SaveLoans(subject.Person, Loans(MortgageLoan(loanId, InterestOnly)));
        var stored = await LoanOf(loanId, subject.PersonId);

        Assert.Equal(InterestOnly, stored.Repayment);
    }

    [Fact]
    public async Task A_loan_submitted_without_a_repayment_profile_stores_null()
    {
        var subject = await database.NewSubjectAsync(Cancellation);
        var loanId = Guid.NewGuid();

        await SaveLoans(subject.Person, Loans(MortgageLoan(loanId)));
        var stored = await LoanOf(loanId, subject.PersonId);

        Assert.True(stored.Present);
        Assert.Null(stored.Repayment);
    }

    [Fact]
    public async Task A_repayment_profile_outside_the_two_allowed_values_is_refused_by_the_check_constraint()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        var refusal = await Assert.ThrowsAsync<PostgresException>(() =>
            SaveLoans(subject.Person, Loans(MortgageLoan(Guid.NewGuid(), "med afdrag"))));

        var bankLoan = await LoanOf(subject.BankLoanId, subject.PersonId);

        Assert.Equal(CheckViolation, refusal.SqlState);
        Assert.Equal("loan_repayment_check", refusal.ConstraintName);

        // The constraint fires on the insert, which runs after the replace's soft delete —
        // so a seeded loan still active is what says the whole call rolled back.
        Assert.False(bankLoan.SoftDeleted);
    }

    [Fact]
    public async Task A_resubmit_overwrites_the_repayment_profile_and_clears_it_when_the_key_is_absent()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        // The same id each time, so each submit lands through ON CONFLICT DO UPDATE rather than as a fresh insert.
        await SaveLoans(subject.Person, Loans(MortgageLoan(subject.MortgageLoanId, Amortising)));
        var amortising = await LoanOf(subject.MortgageLoanId, subject.PersonId);

        await SaveLoans(subject.Person, Loans(MortgageLoan(subject.MortgageLoanId, InterestOnly)));
        var interestOnly = await LoanOf(subject.MortgageLoanId, subject.PersonId);

        await SaveLoans(subject.Person, Loans(MortgageLoan(subject.MortgageLoanId)));
        var cleared = await LoanOf(subject.MortgageLoanId, subject.PersonId);

        Assert.Equal(Amortising, amortising.Repayment);
        Assert.Equal(InterestOnly, interestOnly.Repayment);

        // Taken from excluded like every other loan column, so an omitted key clears
        // the profile rather than preserving the previous submit's.
        Assert.Null(cleared.Repayment);
    }

    [Fact]
    public async Task A_resubmit_without_a_monthly_payment_clears_the_one_a_calculation_stored()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        await SaveLoans(subject.Person, Loans(MortgageLoan(subject.MortgageLoanId, monthlyPayment: StoredPayment)));
        var calculatedLoan = await LoanOf(subject.MortgageLoanId, subject.PersonId);

        await SaveLoans(subject.Person, Loans(MortgageLoan(subject.MortgageLoanId)));
        var clearedLoan = await LoanOf(subject.MortgageLoanId, subject.PersonId);

        Assert.Equal(StoredPayment, calculatedLoan.MonthlyPayment);
        Assert.Null(clearedLoan.MonthlyPayment);
    }

    [Fact]
    public async Task Mortgage_detail_follows_the_submitted_category()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        var asMortgage = await LoanOf(subject.MortgageLoanId, subject.PersonId);

        await SaveLoans(subject.Person, Loans(BankLoan(subject.MortgageLoanId)));
        var asBankLoan = await LoanOf(subject.MortgageLoanId, subject.PersonId);

        Assert.True(asMortgage.HasMortgageDetail);
        Assert.False(asBankLoan.HasMortgageDetail);
        Assert.Equal("banklaan", asBankLoan.Category);
    }

    private static string Loans(params string[] rows) => $"[{string.Join(',', rows)}]";

    private static string MortgageLoan(Guid? id, string? repayment = null, decimal? monthlyPayment = null) => string.Create(
        CultureInfo.InvariantCulture,
        $$"""
        {{Opening(id)}}"category":"realkredit","remaining_debt":{{SubmittedDebt}},"interest_rate":3.5,
         "remaining_term_years":20,"rate_type":"variabel"{{Profile(repayment)}}{{Payment(monthlyPayment)}},"variable_subtype":"f5"}
        """);

    private static string BankLoan(Guid? id) => string.Create(
        CultureInfo.InvariantCulture,
        $$"""
        {{Opening(id)}}"category":"banklaan","remaining_debt":{{SubmittedDebt}},"interest_rate":6.0,
         "remaining_term_years":8,"rate_type":"fast"}
        """);

    /// <summary>
    /// The repayment key, omitted entirely where there is none: an absent key and an
    /// explicit null are different submissions, and only the first is what a client sends.
    /// </summary>
    private static string Profile(string? repayment) =>
        repayment is null ? string.Empty : $",\"repayment\":\"{repayment}\"";

    /// <summary>The monthly payment key, omitted where no calculation stores one.</summary>
    private static string Payment(decimal? monthlyPayment) =>
        monthlyPayment is null
            ? string.Empty
            : string.Create(CultureInfo.InvariantCulture, $",\"monthly_payment\":{monthlyPayment}");

    /// <summary>
    /// The opening brace travels with the id because "no id at all" is one of the sets the
    /// function has to refuse, and omitting the key is the only faithful way to submit it.
    /// </summary>
    private static string Opening(Guid? id) => id is null ? "{" : $$"""{"id":"{{id}}",""";

    private Task SaveLoans(PlatformPerson person, string loansJson) =>
        database.RunAsServiceRole(services => services.GetRequiredService<OnboardingRpc>()
            .SaveOnboardingLoans(person.PersonId, loansJson, propertyId: null, Cancellation));

    private Task<LoanRow> LoanOf(Guid loanId, Guid personId) =>
        database.QueryAsServiceRole(services => Read(services.Context(), loanId, personId));

    private static async Task<LoanRow> Read(PlatformDbContext db, Guid loanId, Guid personId)
    {
        var row = await db.Loans
            .AsNoTracking()
            .Where(candidate => candidate.Id == loanId)
            .Select(candidate => new LoanRow(
                true,
                candidate.DeletedAt != null,
                candidate.DeletedReason,
                candidate.RemainingDebt,
                candidate.Category,
                candidate.Repayment,
                candidate.MonthlyPayment,
                candidate.MortgageLoan != null,
                candidate.People.Count(owner => owner.Id == personId)))
            .SingleOrDefaultAsync(Cancellation);

        return row ?? LoanRow.Missing;
    }

    /// <summary>
    /// One loan as the replace left it. <see cref="Present"/> is carried rather than inferred,
    /// so a hard-deleted row cannot satisfy an assertion about a soft-deleted one.
    /// </summary>
    private sealed record LoanRow(
        bool Present,
        bool SoftDeleted,
        string? DeletedReason,
        decimal? RemainingDebt,
        string? Category,
        string? Repayment,
        decimal? MonthlyPayment,
        bool HasMortgageDetail,
        int LinksToTheOwner)
    {
        internal static LoanRow Missing { get; } = new(false, false, null, null, null, null, null, false, 0);
    }
}
