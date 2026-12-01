using FinoboPlatform.Core.Modules.Calculators.Refinancing;
using FinoboPlatform.Core.Modules.Loans;
using FinoboPlatform.Core.Modules.Onboarding.Registration;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Calculators.Refinancing;

public sealed class StatedLoanTests
{
    [Fact]
    public void A_stored_loan_carries_each_column_the_engine_reads_and_keeps_its_gaps()
    {
        var stored = new Loan
        {
            Id = Guid.Parse("00000000-0000-4000-8000-0000000000b1"),
            PropertyId = null,
            Category = "realkredit",
            RateType = null,
            InterestRate = 4.2m,
            RemainingTermYears = null,
            RemainingDebt = 400_000m,
            Repayment = "afdragsfri",
            Note = "note",
            VariableSubtype = "F3",
            OtherVariableRateType = null,
            RefinancingDate = null,
        };

        Assert.Equal(
            new StatedLoan
            {
                Category = "realkredit",
                RateType = null,
                Repayment = "afdragsfri",
                RatePercent = 4.2m,
                RemainingTermYears = null,
                RemainingDebt = 400_000m,
                MonthlyPayment = null,
            },
            StatedLoan.From(stored));
    }

    [Fact]
    public void An_onboarding_loan_carries_each_field_the_engine_reads()
    {
        var submitted = new OnboardingLoan(
            Id: Guid.Parse("00000000-0000-4000-8000-0000000000b2"),
            Category: "car",
            RemainingDebt: 250_000m,
            InterestRate: 7.5m,
            RemainingTermYears: 10,
            RateType: null,
            Repayment: null,
            Note: null,
            VariableSubtype: null,
            OtherVariableRateType: null,
            RefinancingDate: null)
        {
            MonthlyPayment = 2_967.54m,
        };

        Assert.Equal(
            new StatedLoan
            {
                Category = "car",
                RateType = null,
                Repayment = null,
                RatePercent = 7.5m,
                RemainingTermYears = 10,
                RemainingDebt = 250_000m,
                MonthlyPayment = 2_967.54m,
            },
            StatedLoan.From(submitted));
    }
}
