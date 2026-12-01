using System;
using System.Collections.Generic;

namespace FinoboPlatform.Infrastructure.Persistence.Entities;

public partial class ConsentEvent
{
    public Guid Id { get; set; }

    public Guid PersonId { get; set; }

    public string ConsentType { get; set; } = null!;

    public bool Granted { get; set; }

    public string Source { get; set; } = null!;

    public string PolicyVersion { get; set; } = null!;

    public string? ConsentText { get; set; }

    public DateTime CreatedAt { get; set; }

    public virtual Person Person { get; set; } = null!;
}
