namespace FinoboPlatform.Core.ServiceTokens.Administration;

/// <summary>One row of the CLI's <c>list</c>.</summary>
/// <param name="Id">The id <c>revoke</c> takes.</param>
/// <param name="Name">The human label given at mint time.</param>
/// <param name="LastUsedAt">When the token last authenticated a request, or null; what a rotation reads.</param>
public sealed record ServiceTokenSummary(
    Guid Id,
    string Name,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? LastUsedAt);
