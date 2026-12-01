namespace FinoboPlatform.Core.Modules.Loans;

/// <summary>Whether a loan repays its principal or pays only interest, as the wire and <c>platform.loan</c> spell it.</summary>
public static class LoanRepayments
{
    /// <summary>The principal is repaid along the way.</summary>
    public const string Amortising = "afdrag";

    /// <summary>Only interest is paid.</summary>
    public const string InterestOnly = "afdragsfri";
}
