using System.Net;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FinoboPlatform.ContractTests.EntraMailRouter.OtpSend;

/// <summary>The lines a callout writes, and the address, code and IP that no line may carry.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class OtpSendLoggingTests
{
    private const string HandlerCategory = "FinoboPlatform.EntraMailRouter.OtpSend.OtpSendHandler";

    private static readonly Guid OurTenant = SyntheticAuthenticationEvents.Tenant.TenantId;

    /// <summary>Every path a callout body can take through the router, accepted or refused.</summary>
    public static TheoryData<string, string, string?, HttpStatusCode> Callouts =>
        new()
        {
            { "accepted", OtpSendCalloutSamples.Body(OurTenant), SyntheticAuthenticationEvents.ServiceToken(), HttpStatusCode.OK },
            { "the other spelling", OtpSendCalloutSamples.Body(OurTenant, "onetimecode"), SyntheticAuthenticationEvents.ServiceToken(), HttpStatusCode.OK },
            { "another tenant", OtpSendCalloutSamples.Body(Guid.NewGuid()), SyntheticAuthenticationEvents.ServiceToken(), HttpStatusCode.Forbidden },
            { "no correlation id", OtpSendCalloutSamples.Body(OurTenant, correlationId: null), SyntheticAuthenticationEvents.ServiceToken(), HttpStatusCode.BadRequest },
            { "no token", OtpSendCalloutSamples.Body(OurTenant), null, HttpStatusCode.Unauthorized },
            { "a malformed body", OtpSendCalloutSamples.Body(OurTenant)[..^2], SyntheticAuthenticationEvents.ServiceToken(), HttpStatusCode.BadRequest },
        };

    /// <summary>Every way Resend can fail a send.</summary>
    public static TheoryData<string> Failures => ["refused", "unreachable", "stalled"];

    [Fact]
    public async Task Logs_the_non_secret_fields_of_an_accepted_callout()
    {
        await using var host = await EntraMailRouterHost.StartAsync();

        using var response = await host.PostCalloutAsync(OtpSendCalloutSamples.Body(OurTenant), SyntheticAuthenticationEvents.ServiceToken());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var line = Assert.Single(host.Logs.Records, record => record.Category == HandlerCategory);
        Assert.Equal(OtpSendCalloutSamples.RequestType, line.Fields["RequestType"]);
        Assert.Equal(OtpSendCalloutSamples.Locale, line.Fields["Locale"]);
        Assert.Equal(OtpSendCalloutSamples.Market, line.Fields["Market"]);
        Assert.Equal(OtpSendCalloutSamples.CorrelationId, line.Fields["CorrelationId"]);
        Assert.Equal(OtpSendCalloutSamples.ListenerId, line.Fields["AuthenticationEventListenerId"]);
        Assert.Equal(OtpSendCalloutSamples.ExtensionId, line.Fields["CustomAuthenticationExtensionId"]);
        Assert.Equal(OtpSendCalloutSamples.ClientAppId, line.Fields["ClientAppId"]);
    }

    [Theory]
    [MemberData(nameof(Callouts))]
    public async Task Never_logs_the_address_the_code_or_the_ip(
        string because,
        string body,
        string? token,
        HttpStatusCode expected)
    {
        await using var host = await EntraMailRouterHost.StartAsync();

        using var response = await host.PostCalloutAsync(body, token);

        Assert.True(response.StatusCode == expected, because);
        AssertNoSecretLogged(host.Logs);
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task Logs_a_failed_send_as_an_error_without_the_address_or_the_code(string failure)
    {
        var settings = SyntheticAuthenticationEvents.Settings();
        settings["Resend:Timeout"] = "00:00:00.050";
        await using var host = await EntraMailRouterHost.StartAsync(settings, Failing(failure));

        Assert.Equal(HttpStatusCode.BadGateway, await host.PostAcceptedCalloutAsync(OtpSendCalloutSamples.Body(OurTenant)));

        Assert.Contains(host.Logs.Records, record => record.Category == HandlerCategory && record.Level == LogLevel.Error);

        // The HTTP client's own lines were captured, so the send itself is inside the check below.
        Assert.Contains(host.Logs.Records, record => record.Category.StartsWith("System.Net.Http.HttpClient", StringComparison.Ordinal));
        AssertNoSecretLogged(host.Logs);
    }

    [Fact]
    public async Task Logs_a_recipient_over_the_cap_as_a_warning_without_the_address_or_the_code()
    {
        await using var host = await EntraMailRouterHost.StartAsync();

        for (var send = 0; send < 5; send++)
        {
            await host.PostAcceptedCalloutAsync(OtpSendCalloutSamples.Body(OurTenant));
        }

        Assert.Equal(HttpStatusCode.ServiceUnavailable, await host.PostAcceptedCalloutAsync(OtpSendCalloutSamples.Body(OurTenant)));

        Assert.Contains(host.Logs.Records, record => record.Category == HandlerCategory && record.Level == LogLevel.Warning);
        Assert.DoesNotContain(host.Logs.Records, record => record.Level >= LogLevel.Error);
        AssertNoSecretLogged(host.Logs);
    }

    // The framework's request lines and scopes were captured, so an absence is not a filter's doing.
    private static void AssertNoSecretLogged(CapturingLoggerProvider logs)
    {
        Assert.Contains(logs.Records, record => record.Category.StartsWith("Microsoft.AspNetCore.Hosting", StringComparison.Ordinal));
        Assert.NotEmpty(logs.Scopes);
        var logged = Everything(logs);
        Assert.DoesNotContain(OtpSendCalloutSamples.Address, logged, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(OtpSendCalloutSamples.Code, logged, StringComparison.Ordinal);
        Assert.DoesNotContain(OtpSendCalloutSamples.ClientIp, logged, StringComparison.Ordinal);
    }

    private static ScriptedResendHandler Failing(string failure) => failure switch
    {
        "refused" => ScriptedResendHandler.Refusing(HttpStatusCode.UnprocessableEntity),
        "unreachable" => ScriptedResendHandler.Unreachable(),
        "stalled" => ScriptedResendHandler.Stalling(),
        _ => throw new ArgumentOutOfRangeException(nameof(failure), failure, "No such failure."),
    };

    private static string Everything(CapturingLoggerProvider logs) =>
        string.Join(
            '\n',
            logs.Records
                .Select(record => $"{record.Message} {string.Join(' ', record.Fields.Values)} {record.Exception}")
                .Concat(logs.Scopes));
}
