using System;
using System.Collections.Generic;

namespace FinoboPlatform.Infrastructure.Persistence.Entities;

/// <summary>
/// One row per invite. The address lives on platform.person via invited_person_id. expires_at is set by the API (now() + HouseholdFieldRules.InviteTtl), with no SQL default. Membership stays on platform.person.household_id.
/// </summary>
public partial class HouseholdInvite
{
    public Guid Id { get; set; }

    public Guid HouseholdId { get; set; }

    /// <summary>
    /// The adult who sent the invite. No ON DELETE CASCADE: they leave the household before they can be removed.
    /// </summary>
    public Guid InvitedByPersonId { get; set; }

    /// <summary>
    /// The person being invited. Deleting that person deletes their live invite.
    /// </summary>
    public Guid InvitedPersonId { get; set; }

    /// <summary>
    /// SHA-256 hex of the mailed token (ServiceTokenSecret.Hash). Plaintext is never stored, and authenticated has no grant on this column.
    /// </summary>
    public string TokenHash { get; set; } = null!;

    /// <summary>
    /// Set by the API to now() + HouseholdFieldRules.InviteTtl. No SQL default.
    /// </summary>
    public DateTime ExpiresAt { get; set; }

    public DateTime? AcceptedAt { get; set; }

    public DateTime? RevokedAt { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// When the invite mail was delivered. Null until then, and a row with no mailed_at is never live.
    /// </summary>
    public DateTime? MailedAt { get; set; }

    public virtual Household Household { get; set; } = null!;

    public virtual Person InvitedByPerson { get; set; } = null!;

    public virtual Person InvitedPerson { get; set; } = null!;
}
