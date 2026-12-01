namespace FinoboPlatform.Core.Auth;

/// <summary>A <c>platform.person</c> row created before any account exists for it (D141).</summary>
/// <param name="ClaimExpiresAt">Until when the case stored on the row may be claimed; null where no case is claimable.</param>
public sealed record UnclaimedPerson(
    PersonContact Contact,
    string? FirstName = null,
    string? LastName = null,
    DateTimeOffset? ClaimExpiresAt = null);
