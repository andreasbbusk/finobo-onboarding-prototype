using FinoboPlatform.Api;
using FinoboPlatform.Api.Errors;
using FinoboPlatform.Api.Http.RateLimiting;
using FinoboPlatform.Api.Http.TrustedProxy;
using FinoboPlatform.Api.Modules.Address;
using FinoboPlatform.Api.Modules.Calculators;
using FinoboPlatform.Api.OpenApi;
using FinoboPlatform.Api.OpenApi.RequestValidation;
using FinoboPlatform.Api.Telemetry.Logging;
using FinoboPlatform.Api.Telemetry.Sentry;
using FinoboPlatform.Core.Modules.Calculators.Interfaces;
using FinoboPlatform.UnitTests.Support.Doubles;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>The real calculator endpoint over the real Director and the configured market, recording the stored run.</summary>
internal sealed class CalculatorsApiHost : IAsyncDisposable
{
    /// <summary>The signed-in route.</summary>
    internal const string RefinancingCalculatorPath = "/calculators/refinancing";

    /// <summary>The account the customer token names.</summary>
    internal static readonly Guid AuthUserId = Guid.Parse("6f1b0f24-6b8a-4a54-9f2c-1d0b6d9a4c11");

    /// <summary>The bearer token an authenticated request presents.</summary>
    internal static readonly string BearerToken = SyntheticCustomers.TokenFor(AuthUserId);

    private readonly WebApplication _app;

    private CalculatorsApiHost(WebApplication app, RecordingCalculatorRunner calculator)
    {
        _app = app;
        Calculator = calculator;
        Client = app.GetTestClient();
    }

    /// <summary>A client bound to this host.</summary>
    internal HttpClient Client { get; }

    /// <summary>What the authenticated endpoint asked for instead of a database.</summary>
    internal RecordingCalculatorRunner Calculator { get; }

    /// <summary>Starts the host.</summary>
    /// <param name="guarded">False to build the pipeline without <c>UsePlatformAuthorization()</c>, as a mis-composed host would.</param>
    /// <param name="logs">Where log lines go; the <c>Test</c> environment silences them, so a host given one runs as <c>Staging</c>.</param>
    internal static async Task<CalculatorsApiHost> StartAsync(bool guarded = true, ILoggerProvider? logs = null)
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = logs is null ? PlatformEnvironments.Test : "Staging" });

        builder.WebHost.UseTestServer();

        var calculator = new RecordingCalculatorRunner();
        Wire(builder, calculator);

        // After the wiring, which replaces the logging providers.
        if (logs is not null)
        {
            builder.Logging.AddProvider(logs);
        }

        var app = Build(builder, guarded);
        await app.StartAsync();

        return new CalculatorsApiHost(app, calculator);
    }

    /// <summary>A request carrying the session bearer token.</summary>
    internal static HttpRequestMessage Authenticated(HttpMethod method, string path, string? body) =>
        Presenting(method, path, BearerToken, body);

    /// <summary>A request carrying <paramref name="token"/> as its bearer credential.</summary>
    internal static HttpRequestMessage Presenting(HttpMethod method, string path, string token, string? body)
    {
        var request = Anonymous(method, path, body);
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {token}");

        return request;
    }

    /// <summary>A request with no credential at all.</summary>
    internal static HttpRequestMessage Anonymous(HttpMethod method, string path, string? body = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        }

        return request;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }

    /// <summary>The wiring <c>Program.cs</c> calls, then the seams, so the last registration replaces the module's.</summary>
    private static void Wire(WebApplicationBuilder builder, RecordingCalculatorRunner calculator)
    {
        builder.AddPlatformLogging();
        builder.AddPlatformSentry();
        builder.AddPlatformTrustedProxy();
        builder.AddPlatformRateLimiting();
        builder.AddPlatformErrorHandling();
        builder.AddPlatformOpenApi();
        builder.AddPlatformRequestValidation();
        builder.AddPlatformIdentityAgainstTheSyntheticTenant();
        builder.AddCalculatorsModule();
        builder.AddAddressModule();

        builder.Services.AddSingleton<ICalculatorRunner>(calculator);

        // The tenant's metadata documents at the socket, which the issuer validator
        // fetches through IHttpClientFactory; nothing else this host sends is served.
        builder.Services.ConfigureHttpClientDefaults(
            http => http.ConfigurePrimaryHttpMessageHandler(SyntheticCustomers.Serving));
    }

    private static WebApplication Build(WebApplicationBuilder builder, bool guarded)
    {
        var app = builder.Build();

        if (guarded)
        {
            app.UsePlatformPipeline();
        }
        else
        {
            // Explicit routing suppresses the UseAuthorization a WebApplication adds on its own.
            app.UseRouting();
            app.UsePlatformTrustedProxy();
            app.UsePlatformErrorHandling();
            app.UsePlatformRateLimiting();
            app.UsePlatformResponseContract();
        }

        app.MapCalculatorsEndpoints();
        app.MapPlatformNotFound();

        return app;
    }
}
