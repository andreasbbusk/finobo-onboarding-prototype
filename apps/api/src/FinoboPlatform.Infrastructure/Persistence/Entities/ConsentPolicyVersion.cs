using System;
using System.Collections.Generic;

namespace FinoboPlatform.Infrastructure.Persistence.Entities;

public partial class ConsentPolicyVersion
{
    public Guid Id { get; set; }

    public string PolicyVersion { get; set; } = null!;

    public DateTime EffectiveFrom { get; set; }

    public DateTime CreatedAt { get; set; }

    public string CreatedBy { get; set; } = null!;

    public DateTime? UpdatedAt { get; set; }

    public string? UpdatedBy { get; set; }

    public string? ChangeReason { get; set; }

    public DateTime? CancelledAt { get; set; }

    public string? CancelledBy { get; set; }
}
