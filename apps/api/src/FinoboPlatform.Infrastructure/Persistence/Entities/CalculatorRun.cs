using System;
using System.Collections.Generic;

namespace FinoboPlatform.Infrastructure.Persistence.Entities;

/// <summary>
/// One calculator execution for a person. The signed-in person may read their own rows. The stored input and output live on calculator_audit.
/// </summary>
public partial class CalculatorRun
{
    public Guid Id { get; set; }

    public Guid PersonId { get; set; }

    public string CalculatorKey { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public virtual CalculatorAudit? CalculatorAudit { get; set; }

    public virtual CalculatorResultRefinancing? CalculatorResultRefinancing { get; set; }

    public virtual Person Person { get; set; } = null!;
}
