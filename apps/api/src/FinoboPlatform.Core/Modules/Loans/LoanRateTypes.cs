namespace FinoboPlatform.Core.Modules.Loans;

/// <summary>Whether a loan's rate is fixed or variable, as the wire and <c>platform.loan</c> spell it.</summary>
public static class LoanRateTypes
{
    /// <summary>A rate fixed for the whole term.</summary>
    public const string Fixed = "fast";

    /// <summary>A rate reset along the way.</summary>
    public const string Variable = "variabel";
}
