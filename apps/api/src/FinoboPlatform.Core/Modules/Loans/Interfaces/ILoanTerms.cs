namespace FinoboPlatform.Core.Modules.Loans.Interfaces;

/// <summary>The terms a loan was stated with, as a calculation reads them; any of them may be missing.</summary>
public interface ILoanTerms
{
    /// <summary>Who lent the money, in a stored or wire spelling such as <c>realkredit</c>.</summary>
    string? Category { get; }

    /// <summary>Fixed or variable, in a stored or wire spelling such as <c>fast</c>.</summary>
    string? RateType { get; }

    /// <summary>Amortising or interest-only, in a stored or wire spelling such as <c>afdragsfri</c>.</summary>
    string? Repayment { get; }

    /// <summary>The yearly rate in percent, never a fraction.</summary>
    decimal? InterestRate { get; }

    /// <summary>The whole years left until the loan is repaid.</summary>
    int? RemainingTermYears { get; }

    /// <summary>The principal still owed, in kroner.</summary>
    decimal? RemainingDebt { get; }

    /// <summary>What the customer says the loan costs each month, in kroner, which prices it as given.</summary>
    decimal? MonthlyPayment { get; }
}
