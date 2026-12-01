namespace FinoboPlatform.Core.Modules.Household;

/// <summary>The new invite's id, the raw token to mail, and the inviter's first name.</summary>
/// <param name="AddedPlaceholder">Deleting this invite also deletes the placeholder adult it added.</param>
public sealed record HouseholdInviteIssued(Guid InviteId, string RawToken, string InviterFirstName, bool AddedPlaceholder);
