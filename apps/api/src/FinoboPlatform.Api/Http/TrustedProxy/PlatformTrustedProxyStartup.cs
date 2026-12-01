using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using IPNetwork = System.Net.IPNetwork;

namespace FinoboPlatform.Api.Http.TrustedProxy;

/// <summary>Wires forwarded-header handling and client-IP resolution.</summary>
public static class PlatformTrustedProxyStartup
{
    /// <summary>Binds <see cref="TrustedProxyOptions"/> and derives forwarded-header config from it.</summary>
    public static void AddPlatformTrustedProxy(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services
            .AddOptions<TrustedProxyOptions>()
            .Bind(builder.Configuration.GetSection(TrustedProxyOptions.SectionName));

        builder.Services
            .AddOptions<ForwardedHeadersOptions>()
            .Configure<IOptions<TrustedProxyOptions>>(
                (forwarded, trusted) => Restrict(forwarded, trusted.Value));

        builder.Services.AddSingleton<ClientIpResolver>();
    }

    /// <summary>Applies the forwarded headers. Must run before anything that reads the connection IP.</summary>
    public static void UsePlatformTrustedProxy(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.UseForwardedHeaders();
    }

    private static void Restrict(ForwardedHeadersOptions forwarded, TrustedProxyOptions trusted)
    {
        forwarded.ForwardLimit = trusted.ForwardLimit;

        // The defaults trust loopback, which would let anything reaching the container over loopback
        // rewrite its own address.
        forwarded.KnownProxies.Clear();
        forwarded.KnownIPNetworks.Clear();

        foreach (var network in trusted.KnownNetworks)
        {
            forwarded.KnownIPNetworks.Add(Parse(network));
        }

        // With no known proxies or networks the middleware skips the origin check and honours the
        // header from any caller, so the unconfigured case turns the feature off.
        forwarded.ForwardedHeaders = forwarded.KnownIPNetworks.Count == 0
            ? ForwardedHeaders.None
            : ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    }

    // Thrown rather than skipped: a malformed range dropped silently would leave the
    // allow-list empty, and an empty allow-list turns the feature off.
    private static IPNetwork Parse(string network)
    {
        if (!IPNetwork.TryParse(network, out var parsed))
        {
            throw new InvalidOperationException(
                $"{TrustedProxyOptions.SectionName}:{nameof(TrustedProxyOptions.KnownNetworks)} " +
                $"contains '{network}', which is not a CIDR range.");
        }

        return parsed;
    }
}
