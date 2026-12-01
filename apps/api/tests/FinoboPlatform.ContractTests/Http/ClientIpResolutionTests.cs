using FinoboPlatform.Api.Http;
using FinoboPlatform.Api.Http.TrustedProxy;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using Xunit;

namespace FinoboPlatform.ContractTests.Http;

/// <summary>
/// Trusted-proxy client-IP resolution, asserted on the resolved key. Each negative is paired with a
/// positive, since a pipeline that ignores the header also returns the connection IP.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class ClientIpResolutionTests
{
    private const string ProxySecret = "test-proxy-secret";

    private const string ConnectionAddress = "198.51.100.50";

    private const string ForwardedAddress = "203.0.113.77";

    [Fact]
    public async Task Keys_on_the_forwarded_client_ip_when_the_proxy_secret_matches()
    {
        await using var host = await StartAsync();

        var resolved = await host.GetProbeAsync(
            PlatformTestHost.ClientIpProbe,
            (PlatformTestHost.RemoteIpHeader, ConnectionAddress),
            (PlatformHeaders.ClientIp, ForwardedAddress),
            (PlatformHeaders.ProxySecret, ProxySecret));

        Assert.Equal(ForwardedAddress, resolved);
    }

    [Fact]
    public async Task Falls_back_to_the_connection_ip_when_the_secret_does_not_match()
    {
        await using var host = await StartAsync();

        var resolved = await host.GetProbeAsync(
            PlatformTestHost.ClientIpProbe,
            (PlatformTestHost.RemoteIpHeader, ConnectionAddress),
            (PlatformHeaders.ClientIp, ForwardedAddress),
            (PlatformHeaders.ProxySecret, "wrong-secret"));

        Assert.Equal(ConnectionAddress, resolved);
    }

    [Fact]
    public async Task Falls_back_to_the_connection_ip_when_the_secret_is_missing()
    {
        await using var host = await StartAsync();

        var resolved = await host.GetProbeAsync(
            PlatformTestHost.ClientIpProbe,
            (PlatformTestHost.RemoteIpHeader, ConnectionAddress),
            (PlatformHeaders.ClientIp, ForwardedAddress));

        Assert.Equal(ConnectionAddress, resolved);
    }

    [Fact]
    public async Task Falls_back_to_the_connection_ip_when_the_forwarded_header_is_blank()
    {
        await using var host = await StartAsync();

        var resolved = await host.GetProbeAsync(
            PlatformTestHost.ClientIpProbe,
            (PlatformTestHost.RemoteIpHeader, ConnectionAddress),
            (PlatformHeaders.ClientIp, "   "),
            (PlatformHeaders.ProxySecret, ProxySecret));

        Assert.Equal(ConnectionAddress, resolved);
    }

    [Fact]
    public async Task Falls_back_to_the_connection_ip_when_the_forwarded_header_is_repeated()
    {
        await using var host = await StartAsync();

        var resolved = await host.GetProbeAsync(
            PlatformTestHost.ClientIpProbe,
            (PlatformTestHost.RemoteIpHeader, ConnectionAddress),
            (PlatformHeaders.ClientIp, ForwardedAddress),
            (PlatformHeaders.ClientIp, "203.0.113.99"),
            (PlatformHeaders.ProxySecret, ProxySecret));

        Assert.Equal(ConnectionAddress, resolved);
    }

    // The classful shorthands "123" and "1.2.3" parse too: harmless once the web sends the ingress's
    // entry, and pinned so a change in the framework shows up here.
    [Theory]
    [InlineData(ForwardedAddress, ForwardedAddress)]
    [InlineData("2001:DB8:0:0::1", "2001:db8::1")]
    [InlineData("::ffff:203.0.113.9", "203.0.113.9")]
    [InlineData("123", "0.0.0.123")]
    [InlineData("1.2.3", "1.2.0.3")]
    public async Task Keys_on_the_forwarded_ip_in_its_normalised_form(string forwarded, string expected)
    {
        await using var host = await StartAsync();

        var resolved = await host.GetProbeAsync(
            PlatformTestHost.ClientIpProbe,
            (PlatformTestHost.RemoteIpHeader, ConnectionAddress),
            (PlatformHeaders.ClientIp, forwarded),
            (PlatformHeaders.ProxySecret, ProxySecret));

        Assert.Equal(expected, resolved);
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("1.2.3.4, 5.6.7.8")]
    public async Task Falls_back_to_the_connection_ip_when_the_forwarded_value_is_not_one_address(string forwarded)
    {
        await using var host = await StartAsync();

        var resolved = await host.GetProbeAsync(
            PlatformTestHost.ClientIpProbe,
            (PlatformTestHost.RemoteIpHeader, ConnectionAddress),
            (PlatformHeaders.ClientIp, forwarded),
            (PlatformHeaders.ProxySecret, ProxySecret));

        Assert.Equal(ConnectionAddress, resolved);
    }

    [Fact]
    public async Task Trusts_no_forwarded_ip_when_no_secret_is_configured()
    {
        await using var host = await PlatformTestHost.StartAsync();

        var resolved = await host.GetProbeAsync(
            PlatformTestHost.ClientIpProbe,
            (PlatformTestHost.RemoteIpHeader, ConnectionAddress),
            (PlatformHeaders.ClientIp, ForwardedAddress),
            (PlatformHeaders.ProxySecret, ProxySecret));

        Assert.Equal(ConnectionAddress, resolved);
    }

    private static Task<PlatformTestHost> StartAsync() =>
        PlatformTestHost.StartAsync(new Dictionary<string, string?>
        {
            [$"{TrustedProxyOptions.SectionName}:{nameof(TrustedProxyOptions.Secret)}"] = ProxySecret,
        });
}
