using FinoboPlatform.Api;
using FinoboPlatform.Api.Errors;
using FinoboPlatform.Api.Modules.Otp;
using FinoboPlatform.Api.OpenApi;
using FinoboPlatform.Api.OpenApi.RequestValidation;
using FinoboPlatform.Api.Telemetry.Logging;
using FinoboPlatform.Api.Telemetry.Sentry;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.HubSpotUpload.Interfaces;
using FinoboPlatform.Core.Modules.Otp.Interfaces;
using FinoboPlatform.Core.Sms.Interfaces;
using FinoboPlatform.Core.Telemetry.Interfaces;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>
/// The real OTP endpoints and contract pipeline over a scripted SMS provider and codec. The codec is
/// reversible so a test can name the code it wants verified; <c>OnboardingProofVectorTests</c> covers signing.
/// </summary>
internal sealed class OtpApiHost : IAsyncDisposable
{
    /// <summary>The number every test sends to.</summary>
    internal const string Phone = "+4522334455";

    private readonly WebApplication _app;

    private OtpApiHost(
        WebApplication app,
        ScriptedSmsClient sms,
        RecordingAnalyticsClient analytics,
        RecordingHubSpotUpload hubSpotUpload)
    {
        _app = app;
        Sms = sms;
        Analytics = analytics;
        HubSpotUpload = hubSpotUpload;
        Client = app.GetTestClient();
    }

    /// <summary>A client bound to this host.</summary>
    internal HttpClient Client { get; }

    /// <summary>What the endpoints send instead of reaching inMobile.</summary>
    internal ScriptedSmsClient Sms { get; }

    /// <summary>What the lead handoff captured.</summary>
    internal RecordingAnalyticsClient Analytics { get; }

    /// <summary>What verify queued for HubSpot.</summary>
    internal RecordingHubSpotUpload HubSpotUpload { get; }

    /// <summary>Starts the host, with the OTP module's seams scripted.</summary>
    internal static async Task<OtpApiHost> StartAsync()
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = PlatformEnvironments.Test });

        builder.WebHost.UseTestServer();

        builder.AddPlatformLogging();
        builder.AddPlatformSentry();
        builder.AddPlatformErrorHandling();
        builder.AddPlatformOpenApi();
        builder.AddPlatformRequestValidation();
        builder.AddOtpModule();

        var sms = new ScriptedSmsClient();
        var analytics = new RecordingAnalyticsClient();
        var codec = new ScriptedOtpProofCodec();
        var hubSpotUpload = new RecordingHubSpotUpload();

        builder.Services.AddSingleton<ISmsClient>(sms);
        builder.Services.AddSingleton<IAnalyticsClient>(analytics);
        builder.Services.AddSingleton<IOtpChallengeCodec>(codec);
        builder.Services.AddSingleton<IPhoneVerifiedProofWriter>(codec);
        builder.Services.AddSingleton<IHubSpotUpload>(hubSpotUpload);

        var app = Build(builder);
        await app.StartAsync();

        return new OtpApiHost(app, sms, analytics, hubSpotUpload);
    }

    /// <summary>A JSON request, optionally carrying the challenge cookie.</summary>
    internal static HttpRequestMessage Post(string path, string body, string? challenge = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json"),
        };

        if (challenge is not null)
        {
            request.Headers.TryAddWithoutValidation(
                "Cookie",
                $"{Api.Http.OnboardingCookies.OtpChallenge}={challenge}");
        }

        return request;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }

    private static WebApplication Build(WebApplicationBuilder builder)
    {
        var app = builder.Build();

        app.UsePlatformErrorHandling();
        app.UsePlatformResponseContract();
        app.MapOtpEndpoints();
        app.MapPlatformNotFound();

        return app;
    }
}
