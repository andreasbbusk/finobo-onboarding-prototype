using System;
using System.Collections.Generic;

namespace FinoboPlatform.Infrastructure.Persistence.Entities;

/// <summary>
/// One-time codes standing between a request and its confirmation: Finobo&apos;s own, or the identity tenant&apos;s held by continuation token. Backend-only: no customer grant.
/// </summary>
public partial class AuthFlow
{
    public Guid Id { get; set; }

    public string Kind { get; set; } = null!;

    public Guid PersonId { get; set; }

    public string Subject { get; set; } = null!;

    public string? SecretHash { get; set; }

    public int Attempts { get; set; }

    public DateTime ExpiresAt { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// The identity tenant&apos;s handle on an unfinished flow. Null where the code is Finobo&apos;s own.
    /// </summary>
    public string? ContinuationToken { get; set; }

    public virtual Person Person { get; set; } = null!;
}
