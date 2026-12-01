using System;
using System.Collections.Generic;

namespace FinoboPlatform.Infrastructure.Persistence.Entities;

public partial class Consent
{
    public Guid? PersonId { get; set; }

    public string? ConsentType { get; set; }

    public bool? Granted { get; set; }

    public DateTime? DecidedAt { get; set; }

    public string? PolicyVersion { get; set; }

    public string? Source { get; set; }
}
