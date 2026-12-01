using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Loans;
using FinoboPlatform.Core.Modules.Onboarding;
using FinoboPlatform.Core.Modules.Onboarding.Banks;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Onboarding;

/// <summary>Which stored bank the registered loans suggest. <c>AddressEndpointTests</c> covers the endpoint.</summary>
public sealed class BankListServiceTests
{
    private const string SparekassenDanmark = "64806815";

    private const string JyskeBank = "17616617";

    private const string DanskeBank = "61126228";

    private const string Totalkredit = "21832278";

    private const string Unlisted = "99999999";

    private readonly RecordingBankListRefresh _refresh = new();

    private readonly ScriptedBankRepository _banks = new()
    {
        Stored =
        [
            new BankOption("Sparekassen Danmark", SparekassenDanmark),
            new BankOption("Jyske Bank", JyskeBank),
            new BankOption("Danske Bank", DanskeBank),
            new BankOption("Anden bank", "Anden bank"),
        ],
    };

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_bank_loan_suggests_its_listed_lender()
    {
        var bank = await Service().SuggestAsync([BankLoan(SparekassenDanmark)], Cancellation);

        Assert.Equal("Sparekassen Danmark", bank?.Name);
    }

    [Fact]
    public async Task A_mortgage_suggests_the_listed_bank_that_submitted_it_rather_than_its_institute()
    {
        var bank = await Service().SuggestAsync([Mortgage(submitterCvr: JyskeBank)], Cancellation);

        Assert.Equal("Jyske Bank", bank?.Name);
    }

    [Fact]
    public async Task Mortgages_submitted_by_no_listed_bank_suggest_nothing()
    {
        var bank = await Service().SuggestAsync(
            [Mortgage(submitterCvr: null), Mortgage(submitterCvr: Totalkredit)],
            Cancellation);

        Assert.Null(bank);
    }

    [Fact]
    public async Task An_unknown_CVR_never_suggests_the_option_for_another_bank_and_reads_the_list_once_without_a_refresh()
    {
        var bank = await Service().SuggestAsync(
            [Mortgage(submitterCvr: Unlisted), BankLoan(Unlisted)],
            Cancellation);

        Assert.Null(bank);
        Assert.Equal((1, 0), (_banks.Reads, _refresh.Calls));
    }

    [Fact]
    public async Task A_listed_mortgage_submitter_wins_over_a_listed_bank_loan_lender_before_it()
    {
        var bank = await Service().SuggestAsync(
            [BankLoan(SparekassenDanmark), Mortgage(submitterCvr: JyskeBank)],
            Cancellation);

        Assert.Equal("Jyske Bank", bank?.Name);
    }

    [Fact]
    public async Task Of_two_mortgages_submitted_by_listed_banks_the_first_in_the_providers_order_wins()
    {
        var bank = await Service().SuggestAsync(
            [Mortgage(submitterCvr: DanskeBank), Mortgage(submitterCvr: JyskeBank)],
            Cancellation);

        Assert.Equal("Danske Bank", bank?.Name);
    }

    [Fact]
    public async Task A_mortgage_submitter_that_is_not_listed_falls_through_to_a_listed_bank_loan_lender()
    {
        var bank = await Service().SuggestAsync(
            [Mortgage(submitterCvr: Unlisted), BankLoan(SparekassenDanmark)],
            Cancellation);

        Assert.Equal("Sparekassen Danmark", bank?.Name);
    }

    [Fact]
    public async Task A_bank_loan_with_an_unlisted_lender_suggests_nothing_even_where_its_submitter_is_listed()
    {
        var bank = await Service().SuggestAsync([BankLoan(Unlisted, submitterCvr: JyskeBank)], Cancellation);

        Assert.Null(bank);
    }

    [Fact]
    public async Task Loans_without_a_CVR_suggest_nothing_without_reading_the_list()
    {
        var bank = await Service().SuggestAsync(
            [Mortgage(submitterCvr: null, lenderCvr: null), BankLoan(lenderCvr: null)],
            Cancellation);

        Assert.Null(bank);
        Assert.Equal(0, _banks.Reads);
    }

    [Fact]
    public async Task An_unreadable_list_is_thrown_for_the_caller_to_handle()
    {
        var failure = new InternalErrorException(OnboardingMessages.BanksReadFailed);
        _banks.ReadFailure = failure;

        var thrown = await Assert.ThrowsAsync<InternalErrorException>(
            () => Service().SuggestAsync([BankLoan(SparekassenDanmark)], Cancellation));

        Assert.Same(failure, thrown);
    }

    private BankListService Service() => new(_banks, _refresh, TimeProvider.System);

    private static RegisteredLoan Mortgage(string? submitterCvr, string? lenderCvr = Totalkredit) =>
        AddressFixtures.Loan(LoanCategories.Mortgage, 2_400_000, 4.38m, 26) with
        {
            LenderCvr = lenderCvr,
            RegistrationSubmitterCvr = submitterCvr,
        };

    private static RegisteredLoan BankLoan(string? lenderCvr, string? submitterCvr = null) =>
        AddressFixtures.Loan(LoanCategories.BankLoan, 364_000, null, null) with
        {
            LenderCvr = lenderCvr,
            RegistrationSubmitterCvr = submitterCvr,
        };
}
