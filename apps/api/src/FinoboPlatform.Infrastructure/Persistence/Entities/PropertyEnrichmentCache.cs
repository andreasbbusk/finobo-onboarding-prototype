using System;
using System.Collections.Generic;

namespace FinoboPlatform.Infrastructure.Persistence.Entities;

/// <summary>
/// One enrichment per address slug, shared across customers and holding the registered loans. Backend-only: no customer grant.
/// </summary>
public partial class PropertyEnrichmentCache
{
    public Guid Id { get; set; }

    public string Address { get; set; } = null!;

    public string? BbrNumber { get; set; }

    public string PropertyData { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public DateTime ExpiresAt { get; set; }
}
