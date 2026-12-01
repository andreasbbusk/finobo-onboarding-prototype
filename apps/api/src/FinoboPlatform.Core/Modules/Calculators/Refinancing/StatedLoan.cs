using FinoboPlatform.Core.Modules.Loans.Interfaces;

namespace FinoboPlatform.Core.Modules.Calculators.Refinancing;

// Named properties: three string and three decimal members would compile transposed in a positional record.
/// <summary>A loan as the customer stated it, with any gaps a stored row has.</summary>
public sealed record StatedLoan
{
    /// <summary>Who lent the money, in a stored or wire spelling such as <c>realkredit</c>.</summary>
    public required string? Category { get; init; }

    /// <summary>Fixed or variable, in a stored or wire spelling such as <c>fast</c>.</summary>
    public required string? RateType { get; init; }

    /// <summary>Amortising or interest-only, in a stored or wire spelling such as <c>afdragsfri</c>.</summary>
    public required string? Repayment { get; init; }

    /// <summary>The yearly rate in percent, interest plus any contribution, so 4 means 4 %.</summary>
    public required decimal? RatePercent { get; init; }

    /// <summary>The whole years left until the loan is repaid.</summary>
    public required int? RemainingTermYears { get; init; }

    /// <summary>The principal still owed, in kroner.</summary>
    public required decimal? RemainingDebt { get; init; }

    /// <summary>What the customer says the loan costs each month, in kroner, which prices it as given.</summary>
    public required decimal? MonthlyPayment { get; init; }

    /// <summary>A stored or onboarding loan, with every term it left empty still empty.</summary>
    public static StatedLoan From(ILoanTerms loan)
    {
        ArgumentNullException.ThrowIfNull(loan);

        return new StatedLoan
        {
            Category = loan.Category,
            RateType = loan.RateType,
            Repayment = loan.Repayment,
            RatePercent = loan.InterestRate,
            RemainingTermYears = loan.RemainingTermYears,
            RemainingDebt = loan.RemainingDebt,
            MonthlyPayment = loan.MonthlyPayment,
        };
    }
}
