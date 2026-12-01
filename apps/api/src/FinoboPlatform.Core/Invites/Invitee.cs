namespace FinoboPlatform.Core.Invites;

/// <summary>The person a live invite names, which a signup from the invite link starts from. Never published.</summary>
/// <param name="HasLogin">True when the person already has an <c>auth_user_id</c>.</param>
public sealed record Invitee(Guid PersonId, string? Email, string? FirstName, bool HasLogin);
