using System;
using System.Collections.Generic;

namespace FinoboPlatform.Infrastructure.Persistence.Entities;

/// <summary>
/// A member of the customer consultant group: mail, names and photo from Graph, HubSpot owner id, and the dates they can be booked between. Backend-only: no customer grant.
/// </summary>
public partial class FinoboConsultant
{
    public Guid Id { get; set; }

    public string Email { get; set; } = null!;

    public string? HubspotOwnerId { get; set; }

    public string? FirstName { get; set; }

    public string? LastName { get; set; }

    public DateOnly? ActiveFrom { get; set; }

    public DateOnly? InactiveFrom { get; set; }

    public string? Photo { get; set; }
}
