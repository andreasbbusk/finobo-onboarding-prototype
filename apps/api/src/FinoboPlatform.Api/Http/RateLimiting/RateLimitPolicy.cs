namespace FinoboPlatform.Api.Http.RateLimiting;

/// <summary>One named limit: at most <c>PermitLimit</c> requests per <c>Window</c> for each client <c>Key</c> names.</summary>
/// <param name="Name">The policy name an endpoint opts in with.</param>
/// <param name="IpPermitLimit">For a policy not keyed on the IP, the limit one IP gets over all its clients; null for none.</param>
public sealed record RateLimitPolicy(
    string Name,
    int PermitLimit,
    TimeSpan Window,
    RateLimitKey Key = RateLimitKey.ClientIp,
    int? IpPermitLimit = null);
