using System.Net;
using FinoboPlatform.Infrastructure.HubSpot;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Hosts;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FinoboPlatform.UnitTests.HubSpot;

/// <summary>
/// Which pipeline a configuration produces: HubSpot with an access token, and without one a stand-in that
/// never reaches the network, logging or silent as <see cref="HubSpotOptions.LogWhenUnconfigured"/> says.
/// </summary>
public sealed class HubSpotRegistrationTests
{
    private const string ContactEmail = "anna@example.dk";

    private static readonly HubSpotRequest Search = new(
        "contacts.search",
        HttpMethod.Post,
        $"crm/objects/2026-03/contacts/{Uri.EscapeDataString(ContactEmail)}?idProperty=email")
    {
        Body = new { email = ContactEmail },
        IsReadOnly = true,
    };

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    // The handler is installed as every client's primary handler, so it would see a stand-in that
    // fell through to the network.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Without_an_access_token_nothing_reaches_the_network(bool logWhenUnconfigured)
    {
        using var host = Unconfigured(logWhenUnconfigured);

        var refused = await Assert.ThrowsAsync<HubSpotException>(() =>
            host.Transport.SendAsync(Search, Cancellation));

        Assert.Equal(HubSpotFailureKind.NotConfigured, refused.Kind);
        Assert.Empty(host.Handler.Requests);
    }

    [Fact]
    public async Task With_an_access_token_the_same_call_reaches_the_network()
    {
        using var host = HubSpotTestHost.With(HubSpotTestHost.Answering(HttpStatusCode.NoContent, string.Empty));

        await host.Transport.SendAsync(Search, Cancellation);

        Assert.Single(host.Calls);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_blank_access_token_counts_as_none(string accessToken)
    {
        using var host = HubSpotTestHost.With(
            AnsweringSocket(),
            options =>
            {
                options.AccessToken = accessToken;
                options.LogWhenUnconfigured = false;
            });

        var refused = await Assert.ThrowsAsync<HubSpotException>(() =>
            host.Transport.SendAsync(Search, Cancellation));

        Assert.Equal(HubSpotFailureKind.NotConfigured, refused.Kind);
        Assert.Empty(host.Handler.Requests);
    }

    [Fact]
    public async Task The_development_stand_in_logs_the_method_and_operation_and_nothing_of_the_contact()
    {
        var logger = new RecordingLogger<LoggingHubSpotHandler>();
        using var host = Unconfigured(logWhenUnconfigured: true, logger);

        await Assert.ThrowsAsync<HubSpotException>(() => host.Transport.SendAsync(Search, Cancellation));
        var line = Assert.Single(logger.Entries);

        Assert.Equal(LogLevel.Information, line.Level);
        Assert.Equal(HttpMethod.Post, line.Fields["Method"]);
        Assert.Equal("contacts.search", line.Fields["Operation"]);
        Assert.DoesNotContain("anna", line.Message + string.Join('|', line.Fields.Values), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_null_stand_in_logs_nothing()
    {
        var logger = new RecordingLogger<LoggingHubSpotHandler>();
        using var host = Unconfigured(logWhenUnconfigured: false, logger);

        await Assert.ThrowsAsync<HubSpotException>(() => host.Transport.SendAsync(Search, Cancellation));

        Assert.Empty(logger.Entries);
    }

    private static HubSpotTestHost Unconfigured(
        bool logWhenUnconfigured,
        RecordingLogger<LoggingHubSpotHandler>? logger = null) =>
        HubSpotTestHost.With(
            AnsweringSocket(),
            options =>
            {
                options.AccessToken = null;
                options.LogWhenUnconfigured = logWhenUnconfigured;
            },
            standInLogger: logger);

    /// <summary>A socket that answers every call, so only a refusal before it can fail one.</summary>
    private static RecordingHttpHandler AnsweringSocket() =>
        HubSpotTestHost.Answering(HttpStatusCode.NoContent, string.Empty);
}
