namespace FinoboPlatform.Core.Modules.Calculators.Refinancing;

/// <summary>A field of a stated loan that can be missing and so take a default.</summary>
public enum LoanField
{
    /// <summary>Who lent the money.</summary>
    Category,

    /// <summary>Whether the rate is fixed or variable.</summary>
    RateType,

    /// <summary>Whether the loan repays its principal or pays only interest.</summary>
    Repayment,

    /// <summary>The years left until the loan is repaid.</summary>
    RemainingTermYears,

    /// <summary>The principal still owed.</summary>
    RemainingDebt,
}
