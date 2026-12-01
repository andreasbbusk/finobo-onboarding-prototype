using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Core.Modules.Calculators.Refinancing;
using Xunit;
using static FinoboPlatform.Core.Modules.Calculators.Refinancing.DefaultCause;

namespace FinoboPlatform.UnitTests.Modules.Calculators.Refinancing;

/// <summary>The one place stated loans become engine loans: the spellings, the defaults and what they report.</summary>
public sealed class ExistingLoansTests
{
    // Every field differs from its default, so each row below shows the default it takes.
    private static readonly StatedLoan Complete = new()
    {
        Category = "realkredit",
        RateType = "fast",
        Repayment = "afdragsfri",
        RatePercent = 5m,
        RemainingTermYears = 20,
        RemainingDebt = 1_800_000m,
        MonthlyPayment = null,
    };

    // One row per gap: each nullable column but the rate left empty, a term stated as 0, and a spelling no table lists.
    private static readonly Dictionary<string, (StatedLoan Stated, ExistingLoan Mapped, AppliedDefault Reported)>
        DefaultRows = new()
        {
            ["no category"] = (
                Complete with { Category = null },
                new(LoanCategory.BankLoan, RateType.Fixed, Repayment.InterestOnly, 5m, 20, 1_800_000m),
                new(0, LoanField.Category, Missing)),
            ["no rate type"] = (
                Complete with { RateType = null },
                new(LoanCategory.Mortgage, RateType.Variable, Repayment.InterestOnly, 5m, 20, 1_800_000m),
                new(0, LoanField.RateType, Missing)),
            ["no repayment"] = (
                Complete with { Repayment = null },
                new(LoanCategory.Mortgage, RateType.Fixed, Repayment.Amortising, 5m, 20, 1_800_000m),
                new(0, LoanField.Repayment, Missing)),
            ["no term"] = (
                Complete with { RemainingTermYears = null },
                new(LoanCategory.Mortgage, RateType.Fixed, Repayment.InterestOnly, 5m, 25, 1_800_000m),
                new(0, LoanField.RemainingTermYears, Missing)),
            ["no debt"] = (
                Complete with { RemainingDebt = null },
                new(LoanCategory.Mortgage, RateType.Fixed, Repayment.InterestOnly, 5m, 20, 0m),
                new(0, LoanField.RemainingDebt, Missing)),
            ["a term of 0"] = (
                Complete with { RemainingTermYears = 0 },
                new(LoanCategory.Mortgage, RateType.Fixed, Repayment.InterestOnly, 5m, 25, 1_800_000m),
                new(0, LoanField.RemainingTermYears, Missing)),
            ["a category in the wrong case"] = (
                Complete with { Category = "Realkredit" },
                new(LoanCategory.BankLoan, RateType.Fixed, Repayment.InterestOnly, 5m, 20, 1_800_000m),
                new(0, LoanField.Category, Unrecognised)),
            ["a rate type in the wrong case"] = (
                Complete with { RateType = "Fast" },
                new(LoanCategory.Mortgage, RateType.Variable, Repayment.InterestOnly, 5m, 20, 1_800_000m),
                new(0, LoanField.RateType, Unrecognised)),
            ["a repayment no table lists"] = (
                Complete with { Repayment = "ja" },
                new(LoanCategory.Mortgage, RateType.Fixed, Repayment.Amortising, 5m, 20, 1_800_000m),
                new(0, LoanField.Repayment, Unrecognised)),
        };

    public static TheoryData<string> Gaps => [.. DefaultRows.Keys];

    [Theory]
    [MemberData(nameof(Gaps))]
    public void A_gap_takes_its_default_and_reports_its_field_and_cause(string gap)
    {
        var (stated, defaulted, reported) = DefaultRows[gap];

        var loans = ExistingLoans.From([stated]);

        Assert.Equal(defaulted, Assert.Single(loans.Loans));
        Assert.Equal([reported], loans.AppliedDefaults);
    }

    [Fact]
    public void Every_field_has_a_row_for_its_column_left_empty()
    {
        var missingFields = DefaultRows.Values.Select(row => row.Reported).Where(reported => reported.Cause == Missing);

        Assert.Equal(Enum.GetValues<LoanField>(), missingFields.Select(reported => reported.Field).Distinct().Order());
    }

    [Fact]
    public void A_complete_loan_takes_no_default()
    {
        var loans = ExistingLoans.From([Complete]);

        Assert.Equal(
            new ExistingLoan(LoanCategory.Mortgage, RateType.Fixed, Repayment.InterestOnly, 5m, 20, 1_800_000m),
            Assert.Single(loans.Loans));
        Assert.Empty(loans.AppliedDefaults);
    }

    [Theory]
    [InlineData("realkredit", LoanCategory.Mortgage)]
    [InlineData("banklaan", LoanCategory.BankLoan)]
    public void Each_category_spelling_maps_to_its_engine_category(string spelling, LoanCategory category)
    {
        var loans = ExistingLoans.From([Complete with { Category = spelling }]);

        Assert.Equal(category, Assert.Single(loans.Loans).LoanCategory);
        Assert.Empty(loans.AppliedDefaults);
    }

    [Theory]
    [InlineData("fast", RateType.Fixed)]
    [InlineData("variabel", RateType.Variable)]
    public void Each_rate_type_spelling_maps_to_its_engine_rate_type(string spelling, RateType rateType)
    {
        var loans = ExistingLoans.From([Complete with { RateType = spelling }]);

        Assert.Equal(rateType, Assert.Single(loans.Loans).RateType);
        Assert.Empty(loans.AppliedDefaults);
    }

    [Theory]
    [InlineData("afdrag", Repayment.Amortising)]
    [InlineData("afdragsfri", Repayment.InterestOnly)]
    public void Each_repayment_spelling_maps_to_its_engine_repayment(string spelling, Repayment repayment)
    {
        var loans = ExistingLoans.From([Complete with { Repayment = spelling }]);

        Assert.Equal(repayment, Assert.Single(loans.Loans).Repayment);
        Assert.Empty(loans.AppliedDefaults);
    }

    [Theory]
    [InlineData("car", LoanCategory.CarLoan)]
    [InlineData("consumer", LoanCategory.ConsumerLoan)]
    [InlineData("student", LoanCategory.StudentLoan)]
    [InlineData("family", LoanCategory.FamilyLoan)]
    public void A_loan_off_the_home_prices_amortising_at_a_variable_rate_and_records_no_gap(
        string spelling, LoanCategory category)
    {
        var loans = ExistingLoans.From([Complete with { Category = spelling, RateType = null, Repayment = null }]);

        Assert.Equal(
            new ExistingLoan(category, RateType.Variable, Repayment.Amortising, 5m, 20, 1_800_000m),
            Assert.Single(loans.Loans));
        Assert.Empty(loans.AppliedDefaults);
    }

    // Derived from the payment, the term may be absent, 0 or past 50 years.
    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(69)]
    public void A_stated_payment_prices_the_loan_without_a_term_and_records_no_gap_for_one(int? years)
    {
        var car = Complete with
        {
            Category = "car",
            RateType = null,
            Repayment = null,
            RemainingTermYears = years,
            MonthlyPayment = 0m,
        };

        var loans = ExistingLoans.From([car]);

        Assert.Equal(
            new ExistingLoan(LoanCategory.CarLoan, RateType.Variable, Repayment.Amortising, 5m, null, 1_800_000m, 0m),
            Assert.Single(loans.Loans));
        Assert.Empty(loans.AppliedDefaults);
    }

    [Fact]
    public void Loans_keep_their_order_and_each_default_names_its_loans_position()
    {
        var second = Complete with { Category = "banklaan", RemainingTermYears = null, RemainingDebt = 250_000m };

        var loans = ExistingLoans.From([Complete, second]);

        Assert.Equal([LoanCategory.Mortgage, LoanCategory.BankLoan], loans.Loans.Select(loan => loan.LoanCategory));
        Assert.Equal([1_800_000m, 250_000m], loans.Loans.Select(loan => loan.RemainingDebt));
        Assert.Equal([new AppliedDefault(1, LoanField.RemainingTermYears, Missing)], loans.AppliedDefaults);
    }

    [Fact]
    public void A_rate_of_0_is_kept_as_a_real_rate_and_takes_no_default()
    {
        var loans = ExistingLoans.From([Complete, Complete with { RatePercent = 0m }]);

        Assert.Equal([5m, 0m], loans.Loans.Select(loan => loan.RatePercent));
        Assert.Empty(loans.AppliedDefaults);
    }

    // The Director refuses a loan with no rate as missing base data, so one reaching the mapping is a defect.
    [Fact]
    public void Mapping_a_loan_with_no_rate_is_the_callers_defect_not_a_default() =>
        Assert.Throws<ArgumentException>("stated", () => ExistingLoans.From([Complete with { RatePercent = null }]));

    [Fact]
    public void A_rate_outside_the_engines_range_is_refused_not_defaulted() =>
        Assert.Throws<ArgumentOutOfRangeException>(
            nameof(ExistingLoan.RatePercent),
            () => ExistingLoans.From([Complete with { RatePercent = 100.01m }]));

    [Theory]
    [InlineData(-1)]
    [InlineData(51)]
    public void A_term_outside_the_engines_range_other_than_0_is_refused_not_defaulted(int years) =>
        Assert.Throws<ArgumentOutOfRangeException>(
            nameof(ExistingLoan.RemainingTermYears),
            () => ExistingLoans.From([Complete with { RemainingTermYears = years }]));

    [Fact]
    public void A_negative_debt_is_refused_not_defaulted() =>
        Assert.Throws<ArgumentOutOfRangeException>(
            nameof(ExistingLoan.RemainingDebt),
            () => ExistingLoans.From([Complete with { RemainingDebt = -0.01m }]));
}
