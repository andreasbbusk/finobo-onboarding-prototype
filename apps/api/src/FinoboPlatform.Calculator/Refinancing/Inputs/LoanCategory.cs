namespace FinoboPlatform.Calculator.Refinancing.Inputs;

/// <summary>Who lent the money and what for, which decides what stands behind the loan.</summary>
public enum LoanCategory
{
    /// <summary>A mortgage-credit loan funded by bonds (realkredit).</summary>
    Mortgage,

    /// <summary>A loan from a bank, with no bonds behind it.</summary>
    BankLoan,

    /// <summary>A loan for a car (billån).</summary>
    CarLoan,

    /// <summary>A consumer loan with no security (forbrugslån).</summary>
    ConsumerLoan,

    /// <summary>A state student loan (SU-lån).</summary>
    StudentLoan,

    /// <summary>A loan from family or friends (familielån).</summary>
    FamilyLoan,

    /// <summary>Any other loan.</summary>
    OtherLoan,
}
