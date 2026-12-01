using System;
using System.Collections.Generic;

namespace FinoboPlatform.Infrastructure.Persistence.Entities;

/// <summary>
/// One row per meeting booking attempt, keyed by a hash of the email. Backend-only: no customer grant.
/// </summary>
public partial class MeetingBooking
{
    public Guid Id { get; set; }

    public string EmailKey { get; set; } = null!;

    public DateTime StartsAt { get; set; }

    public string Status { get; set; } = null!;

    public DateTime? LeaseExpiresAt { get; set; }

    public short? HttpStatus { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? ResolvedAt { get; set; }

    public DateTime ExpiresAt { get; set; }

    public DateTime? EndsAt { get; set; }

    public Guid? ConsultantId { get; set; }

    public string? CalendarEventId { get; set; }
}
