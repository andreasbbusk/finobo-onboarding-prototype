using System;
using System.Collections.Generic;

namespace FinoboPlatform.Infrastructure.Persistence.Entities;

public partial class Goal
{
    public Guid Id { get; set; }

    public Guid PersonId { get; set; }

    public string Kind { get; set; } = null!;

    public string? FreeText { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }

    public virtual Person Person { get; set; } = null!;
}
