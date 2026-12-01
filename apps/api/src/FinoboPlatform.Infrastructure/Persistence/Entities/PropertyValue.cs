using System;
using System.Collections.Generic;

namespace FinoboPlatform.Infrastructure.Persistence.Entities;

public partial class PropertyValue
{
    public Guid Id { get; set; }

    public Guid PropertyId { get; set; }

    public decimal Value { get; set; }

    public string Source { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public virtual Property Property { get; set; } = null!;
}
