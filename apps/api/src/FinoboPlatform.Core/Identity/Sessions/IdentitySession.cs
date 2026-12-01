namespace FinoboPlatform.Core.Identity.Sessions;

/// <summary>A session the identity provider issued.</summary>
/// <param name="AccountId">The provider's object id, held in <c>platform.person.auth_user_id</c>.</param>
/// <param name="Username">The sign-in address, if the token carried one.</param>
/// <param name="ExpiresAt">Access-token expiry as Unix seconds, if the provider gave a lifetime.</param>
public sealed record IdentitySession(
    Guid AccountId,
    string? Username,
    string AccessToken,
    string RefreshToken,
    long? ExpiresAt);
