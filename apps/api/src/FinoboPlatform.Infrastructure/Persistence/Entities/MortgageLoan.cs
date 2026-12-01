using System;
using System.Collections.Generic;

namespace FinoboPlatform.Infrastructure.Persistence.Entities;

public partial class MortgageLoan
{
    public Guid LoanId { get; set; }

    public string? VariableSubtype { get; set; }

    public string? OtherVariableRateType { get; set; }

    public DateTime? RefinancingDate { get; set; }

    public virtual Loan Loan { get; set; } = null!;
}
