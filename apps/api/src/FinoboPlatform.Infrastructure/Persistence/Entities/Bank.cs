using System;
using System.Collections.Generic;

namespace FinoboPlatform.Infrastructure.Persistence.Entities;

/// <summary>
/// The banks offered in onboarding, copied from a HubSpot property&apos;s visible options. Backend-only: no customer grant.
/// </summary>
public partial class Bank
{
    public string Name { get; set; } = null!;

    public string HubspotValue { get; set; } = null!;

    public DateTime UpdatedAt { get; set; }
}
