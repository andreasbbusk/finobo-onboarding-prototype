using FinoboPlatform.Core.Security;

namespace FinoboPlatform.Api.Http.TrustedProxy;

/// <summary>Whether a request presents the proxy secret, which proves it came from our web tier.</summary>
internal static class ProxySecret
{
    /// <summary>
    /// Whether the <see cref="PlatformHeaders.ProxySecret"/> header holds exactly one value, and it is
    /// <paramref name="expected"/>. A repeated header is refused, because that is the header-injection shape.
    /// </summary>
    /// <param name="expected">The configured secret; unset trusts no request.</param>
    internal static bool IsPresented(string? expected, IEnumerable<string?>? presented) =>
        !string.IsNullOrEmpty(expected)
        && presented?.ToArray() is [{ Length: > 0 } value]
        && SecretComparer.Matches(value, expected);
}
