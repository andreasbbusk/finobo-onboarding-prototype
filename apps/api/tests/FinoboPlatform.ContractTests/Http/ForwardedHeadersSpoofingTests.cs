using FinoboPlatform.Api.Http;
using FinoboPlatform.Api.Http.TrustedProxy;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using Xunit;

namespace FinoboPlatform.ContractTests.Http;

/// <summary>
/// <c>X-Forwarded-For</c> is honoured only from the ingress network; trusted from anyone, it would
/// let a caller present any address to a limiter keyed on the client IP.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class ForwardedHeadersSpoofingTests
{
    private const string ConnectionAddress = "10.1.2.3";

    private const string SpoofedAddress = "203.0.113.9";

    private const string IngressNetwork = "10.1.0.0/16";

    private const string CallerAddress = "198.51.100.7";

    [Fact]
    public async Task Ignores_a_forwarded_address_from_an_untrusted_network()
    {
        await using var host = await PlatformTestHost.StartAsync();

        var resolved = await host.GetProbeAsync(
            PlatformTestHost.ConnectionIpProbe,
            (PlatformTestHost.RemoteIpHeader, ConnectionAddress),
            ("X-Forwarded-For", SpoofedAddress));

        Assert.Equal(ConnectionAddress, resolved);
    }

    [Fact]
    public async Task Honours_a_forwarded_address_from_the_ingress_network()
    {
        await using var host = await StartWithIngressAsync(IngressNetwork);

        var resolved = await host.GetProbeAsync(
            PlatformTestHost.ConnectionIpProbe,
            (PlatformTestHost.RemoteIpHeader, ConnectionAddress),
            ("X-Forwarded-For", SpoofedAddress));

        Assert.Equal(SpoofedAddress, resolved);
    }

    [Fact]
    public async Task Ignores_a_forwarded_address_from_a_neighbouring_network()
    {
        await using var host = await StartWithIngressAsync("10.2.0.0/16");

        var resolved = await host.GetProbeAsync(
            PlatformTestHost.ConnectionIpProbe,
            (PlatformTestHost.RemoteIpHeader, ConnectionAddress),
            ("X-Forwarded-For", SpoofedAddress));

        Assert.Equal(ConnectionAddress, resolved);
    }

    [Fact]
    public async Task Ignores_a_forwarded_address_from_loopback()
    {
        await using var host = await PlatformTestHost.StartAsync();

        var resolved = await host.GetProbeAsync(
            PlatformTestHost.ConnectionIpProbe,
            (PlatformTestHost.RemoteIpHeader, "127.0.0.1"),
            ("X-Forwarded-For", SpoofedAddress));

        Assert.Equal("127.0.0.1", resolved);
    }

    [Fact]
    public async Task A_spoofed_forwarded_address_does_not_become_the_rate_limit_key()
    {
        await using var host = await PlatformTestHost.StartAsync();

        var resolved = await host.GetProbeAsync(
            PlatformTestHost.ClientIpProbe,
            (PlatformTestHost.RemoteIpHeader, ConnectionAddress),
            ("X-Forwarded-For", SpoofedAddress),
            (PlatformHeaders.ClientIp, SpoofedAddress));

        Assert.Equal(ConnectionAddress, resolved);
    }

    // The setting api.bicep deploys: the ingress reaches the app over IPv4 loopback, which Kestrel's
    // dual-mode socket reports IPv4-mapped, and appends the caller as the rightmost entry.
    [Fact]
    public async Task Keys_a_direct_call_on_the_rightmost_entry_the_ingress_appended()
    {
        await using var host = await StartWithIngressAsync("127.0.0.1/32");

        var resolved = await host.GetProbeAsync(
            PlatformTestHost.ClientIpProbe,
            (PlatformTestHost.RemoteIpHeader, "::ffff:127.0.0.1"),
            ("X-Forwarded-For", $"{SpoofedAddress}, {CallerAddress}"));

        Assert.Equal(CallerAddress, resolved);
    }

    private static Task<PlatformTestHost> StartWithIngressAsync(string network) =>
        PlatformTestHost.StartAsync(new Dictionary<string, string?>
        {
            [$"{TrustedProxyOptions.SectionName}:{nameof(TrustedProxyOptions.KnownNetworks)}:0"] = network,
        });
}
