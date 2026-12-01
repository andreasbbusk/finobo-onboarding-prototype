using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Text.Json;
using FinoboPlatform.Api.Modules.Onboarding.Requests;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.Core.Modules.Calculators.Refinancing;
using FinoboPlatform.Core.Modules.Loans;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Calculators;

/// <summary>
/// Every spelling the wire's loan input allows reaches its engine value through the one spelling table, so a spelling
/// added to the contract fails here until <see cref="LoanSpellings"/> lists it.
/// </summary>
public sealed class WireLoanSpellingTests
{
    private const string CategoryField = "category";

    private const string RateTypeField = "rateType";

    private const string RepaymentField = "repayment";

    private static readonly string[] SpelledFields = [CategoryField, RateTypeField, RepaymentField];

    // Written out rather than read from LoanSpellings, so a spelling mapped to the wrong value fails here.
    private static readonly Dictionary<string, Enum> EngineValues = new()
    {
        [LoanCategories.Mortgage] = LoanCategory.Mortgage,
        [LoanCategories.BankLoan] = LoanCategory.BankLoan,
        [LoanCategories.CarLoan] = LoanCategory.CarLoan,
        [LoanCategories.ConsumerLoan] = LoanCategory.ConsumerLoan,
        [LoanCategories.StudentLoan] = LoanCategory.StudentLoan,
        [LoanCategories.FamilyLoan] = LoanCategory.FamilyLoan,
        [LoanRateTypes.Fixed] = RateType.Fixed,
        [LoanRateTypes.Variable] = RateType.Variable,
        [LoanRepayments.Amortising] = Repayment.Amortising,
        [LoanRepayments.InterestOnly] = Repayment.InterestOnly,
    };

    public static TheoryData<string, string> AllowedSpellings
    {
        get
        {
            var spellings = new TheoryData<string, string>();

            foreach (var spelledField in SpelledFields)
            {
                foreach (var spelling in AllowedOn(spelledField))
                {
                    spellings.Add(spelledField, spelling);
                }
            }

            return spellings;
        }
    }

    [Fact]
    public void Each_spelled_field_allows_at_least_two_spellings() =>
        Assert.All(SpelledFields, field => Assert.True(AllowedOn(field).Count >= 2, field));

    [Theory]
    [MemberData(nameof(AllowedSpellings))]
    public void Each_allowed_spelling_maps_to_its_engine_value_without_a_default(string field, string spelling)
    {
        var loan = RefinancingCalculatorBodies.LoanOf(field == CategoryField ? spelling : LoanCategories.Mortgage);
        loan[field] = spelling;
        var input = loan.Deserialize<LoanInput>(JsonSerializerOptions.Web)!;

        var loans = ExistingLoans.From([StatedLoan.From(input.ToLoan())]);

        Assert.Empty(loans.AppliedDefaults);
        Assert.Equal(EngineValues[spelling], EngineValueOf(loans.Loans[0], field));
    }

    private static Enum EngineValueOf(ExistingLoan loan, string field) => field switch
    {
        CategoryField => loan.LoanCategory,
        RateTypeField => loan.RateType,
        _ => loan.Repayment,
    };

    private static IReadOnlyCollection<string> AllowedOn(string field) =>
        field == CategoryField
            ? WireLoanKinds.Categories
            : [.. typeof(HomeLoanInput).GetProperties()
                .Single(property => WireNames.Of(property) == field)
                .GetCustomAttribute<AllowedValuesAttribute>()!.Values.Cast<string>()];
}
