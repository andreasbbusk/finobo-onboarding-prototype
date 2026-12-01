using FinoboPlatform.Calculator.Refinancing.Inputs;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Refinancing.Inputs;

public sealed class LoanCategoryFactsTests
{
    private static readonly Dictionary<LoanCategory, (bool BoughtBackAtAFixedRate, bool SecuredOnProperty, bool UsesLendingRoom)>
        Facts = new()
        {
            [LoanCategory.Mortgage] = (true, true, true),
            [LoanCategory.BankLoan] = (false, true, false),
            [LoanCategory.CarLoan] = (false, false, false),
            [LoanCategory.ConsumerLoan] = (false, false, false),
            [LoanCategory.StudentLoan] = (false, false, false),
            [LoanCategory.FamilyLoan] = (false, false, false),
            [LoanCategory.OtherLoan] = (false, false, false),
        };

    private static readonly Dictionary<LoanCategory, (RateType, Repayment)?> RateTerms = new()
    {
        [LoanCategory.Mortgage] = null,
        [LoanCategory.BankLoan] = null,
        [LoanCategory.CarLoan] = (RateType.Variable, Repayment.Amortising),
        [LoanCategory.ConsumerLoan] = (RateType.Variable, Repayment.Amortising),
        [LoanCategory.StudentLoan] = (RateType.Variable, Repayment.Amortising),
        [LoanCategory.FamilyLoan] = (RateType.Variable, Repayment.Amortising),
        [LoanCategory.OtherLoan] = (RateType.Variable, Repayment.Amortising),
    };

    public static TheoryData<LoanCategory> Categories => [.. Enum.GetValues<LoanCategory>()];

    [Theory]
    [MemberData(nameof(Categories))]
    public void Each_category_decides_whether_a_fixed_rate_is_bought_back_the_loan_is_on_the_property_and_takes_room(
        LoanCategory category)
    {
        var loan = new ExistingLoan(category, RateType.Fixed, Repayment.Amortising, 4m, 20, 500_000m);

        Assert.Equal(
            Facts[category],
            (LoanCategoryFacts.IsBoughtBack(loan), LoanCategoryFacts.IsSecuredOnProperty(loan), LoanCategoryFacts.UsesLendingRoom(loan)));
    }

    [Theory]
    [MemberData(nameof(Categories))]
    public void Each_category_decides_whether_its_loans_own_rate_type_and_repayment_price_them(LoanCategory category) =>
        Assert.Equal(RateTerms[category], LoanCategoryFacts.RateTermsOf(category));

    [Fact]
    public void A_variable_rate_mortgage_is_taken_at_par() =>
        Assert.False(LoanCategoryFacts.IsBoughtBack(
            new ExistingLoan(LoanCategory.Mortgage, RateType.Variable, Repayment.Amortising, 4m, 20, 500_000m)));
}
