using System;
using System.Collections.Generic;

namespace FinoboPlatform.Infrastructure.Persistence.Entities;

/// <summary>
/// A Copenhagen date the meeting link offers no time on. Backend-only: no customer grant, and the API only reads it.
/// </summary>
public partial class MeetingClosedDay
{
    public DateOnly Day { get; set; }

    public string Name { get; set; } = null!;

    public DateTime CreatedAt { get; set; }
}
