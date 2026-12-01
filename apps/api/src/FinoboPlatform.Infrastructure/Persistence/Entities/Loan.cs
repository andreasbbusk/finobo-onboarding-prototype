using System;
using System.Collections.Generic;

namespace FinoboPlatform.Infrastructure.Persistence.Entities;

public partial class Loan
{
    public Guid Id { get; set; }

    public Guid? PropertyId { get; set; }

    public string? Category { get; set; }

    public string? RateType { get; set; }

    public decimal? InterestRate { get; set; }

    public int? RemainingTermYears { get; set; }

    public decimal? RemainingDebt { get; set; }

    public string? Note { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public string? DeletedReason { get; set; }

    public DateTime? DeletedAt { get; set; }

    /// <summary>
    /// Whether the loan is on an amortising (afdrag) or interest-only (afdragsfri) profile.
    /// </summary>
    public string? Repayment { get; set; }

    /// <summary>
    /// What the loan costs each month today, in whole kroner, from the onboarding calculation that wrote the row. Null on a row written without one.
    /// </summary>
    public decimal? MonthlyPayment { get; set; }

    public virtual MortgageLoan? MortgageLoan { get; set; }

    public virtual Property? Property { get; set; }

    public virtual ICollection<Person> People { get; set; } = new List<Person>();
}
