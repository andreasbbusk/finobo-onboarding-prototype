using System;
using System.Collections.Generic;

namespace FinoboPlatform.Infrastructure.Persistence.Entities;

/// <summary>
/// Income history per adult. One row is one recorded gross/net pair; current is the latest by (created_at, id). Amounts on the latest row may be corrected in place; older rows stay. No previous_* columns — history is the other rows for that person_id.
/// </summary>
public partial class Economy
{
    public Guid Id { get; set; }

    public Guid PersonId { get; set; }

    /// <summary>
    /// When this pair was written. Storage/order only, not a GET field: orders the history arrays and decides which row is current. clock_timestamp() so two inserts in one transaction never share a stamp.
    /// </summary>
    public DateTime CreatedAt { get; set; }

    public decimal GrossIncomeMonthly { get; set; }

    public decimal NetIncomeMonthly { get; set; }

    public virtual Person Person { get; set; } = null!;
}
