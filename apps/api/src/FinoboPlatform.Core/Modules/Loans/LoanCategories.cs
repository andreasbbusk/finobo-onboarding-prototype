namespace FinoboPlatform.Core.Modules.Loans;

/// <summary>Who lent the money, as the wire and <c>platform.loan</c> spell it.</summary>
public static class LoanCategories
{
    /// <summary>A mortgage-credit loan.</summary>
    public const string Mortgage = "realkredit";

    /// <summary>A bank loan.</summary>
    public const string BankLoan = "banklaan";

    /// <summary>A car loan.</summary>
    public const string CarLoan = "car";

    /// <summary>A consumer loan.</summary>
    public const string ConsumerLoan = "consumer";

    /// <summary>A student loan.</summary>
    public const string StudentLoan = "student";

    /// <summary>A loan from family or friends.</summary>
    public const string FamilyLoan = "family";
}
