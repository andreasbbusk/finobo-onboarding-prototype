using System.Net;
using Microsoft.Extensions.Options;

namespace FinoboPlatform.Api.Http.TrustedProxy;

/// <summary>
/// Resolves the single IP a request is attributed to, which is what the rate limiter
/// partitions on. See <c>docs/api/shared/client-ip.md</c>.
/// </summary>
public sealed class ClientIpResolver(IOptions<TrustedProxyOptions> options)
{
    /// <summary>The IP this request is attributed to.</summary>
    /// <returns>The forwarded end-user IP where the proxy secret proves it, else the connection IP.</returns>
    public string Resolve(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return TryResolveForwarded(context.Request, out var forwarded)
            ? forwarded
            : context.Connection.RemoteIpAddress?.ToString() ?? string.Empty;
    }

    private bool TryResolveForwarded(HttpRequest request, out string forwarded)
    {
        forwarded = string.Empty;

        // Parsed and normalised, so a value that is not one address never becomes a partition of its own.
        if (!ProxySecret.IsPresented(options.Value.Secret, request.Headers[PlatformHeaders.ProxySecret])
            || !TrySingleValue(request, PlatformHeaders.ClientIp, out var candidate)
            || !IPAddress.TryParse(candidate.Trim(), out var address))
        {
            return false;
        }

        forwarded = (address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address).ToString();
        return true;
    }

    // Exactly one value: a repeated header is the header-injection shape, and taking one of two
    // would let the caller choose the address the limiter keys on.
    private static bool TrySingleValue(HttpRequest request, string name, out string value)
    {
        var header = request.Headers[name];
        value = header.Count == 1 ? header[0] ?? string.Empty : string.Empty;
        return header.Count == 1 && value.Length > 0;
    }
}
