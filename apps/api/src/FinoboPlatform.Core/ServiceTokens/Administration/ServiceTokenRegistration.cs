namespace FinoboPlatform.Core.ServiceTokens.Administration;

/// <summary>A token about to be written. The plaintext is not among its fields.</summary>
/// <param name="Purpose">Which integration the token authenticates.</param>
/// <param name="Name">The human label the rotation runbook reads, e.g. <c>hubspot-prod</c>.</param>
/// <param name="TokenHash">The only form of the secret that is ever persisted.</param>
public sealed record ServiceTokenRegistration(
    ServiceTokenPurpose Purpose,
    string Name,
    string TokenHash,
    DateTimeOffset? ExpiresAt);
