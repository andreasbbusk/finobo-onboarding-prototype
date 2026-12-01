using System;
using System.Collections.Generic;

namespace FinoboPlatform.Infrastructure.Persistence.Entities;

/// <summary>
/// The figures one refinancing run showed, in whole kroner, and the rules version that produced them. The signed-in person may read their own rows.
/// </summary>
public partial class CalculatorResultRefinancing
{
    public Guid RunId { get; set; }

    public string RulesVersion { get; set; } = null!;

    public decimal CurrentMonthlyPayment { get; set; }

    public decimal NewMonthlyPayment { get; set; }

    public decimal MonthlySavings { get; set; }

    public decimal YearlySavings { get; set; }

    public decimal DebtReduction { get; set; }

    public decimal FreeEquity { get; set; }

    /// <summary>
    /// The loan-to-value the run showed: a fraction rounded to 4 decimals, not kroner, in an unbounded numeric since it is never capped.
    /// </summary>
    public decimal LoanToValue { get; set; }

    public virtual CalculatorRun Run { get; set; } = null!;
}
