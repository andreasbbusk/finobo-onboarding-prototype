using System;
using System.Collections.Generic;

namespace FinoboPlatform.Infrastructure.Persistence.Entities;

/// <summary>
/// The engine input and result of one calculator run, enough to recompute it. No customer grant and no customer policy.
/// </summary>
public partial class CalculatorAudit
{
    public Guid RunId { get; set; }

    public string Input { get; set; } = null!;

    public string Output { get; set; } = null!;

    public virtual CalculatorRun Run { get; set; } = null!;
}
