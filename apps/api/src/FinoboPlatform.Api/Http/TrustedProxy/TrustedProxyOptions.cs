namespace FinoboPlatform.Api.Http.TrustedProxy;

/// <summary>
/// Which networks may rewrite the connection IP, and the secret that proves a forwarded
/// client IP came from our web tier.
/// </summary>
public sealed class TrustedProxyOptions
{
    /// <summary>Configuration section this binds from.</summary>
    public const string SectionName = "TrustedProxy";

    /// <summary>
    /// Secret presented in <see cref="PlatformHeaders.ProxySecret"/>. Unset trusts no forwarded IP.
    /// </summary>
    public string? Secret { get; set; }

    /// <summary>
    /// CIDR ranges allowed to set <c>X-Forwarded-For</c>, scoped to the ingress. Empty —
    /// the default — ignores the forwarded headers and keeps the connection IP.
    /// </summary>
    public IList<string> KnownNetworks { get; } = [];

    /// <summary>
    /// How many entries to consume from the right of <c>X-Forwarded-For</c>. Larger than
    /// the real chain — one ingress — lets a caller prepend an address of its own.
    /// </summary>
    public int ForwardLimit { get; set; } = 1;
}
