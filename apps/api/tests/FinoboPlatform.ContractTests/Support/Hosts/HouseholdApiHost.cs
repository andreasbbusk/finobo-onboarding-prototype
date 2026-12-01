using FinoboPlatform.Api;
using FinoboPlatform.Api.Errors;
using FinoboPlatform.Api.Http.RateLimiting;
using FinoboPlatform.Api.Http.TrustedProxy;
using FinoboPlatform.Api.Modules.Household;
using FinoboPlatform.Api.OpenApi;
using FinoboPlatform.Api.OpenApi.RequestValidation;
using FinoboPlatform.Api.Telemetry.Logging;
using FinoboPlatform.Api.Telemetry.Sentry;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.Core.Email.Interfaces;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>
/// The real household endpoint, the real guards and the real contract pipeline, with
/// a scripted tenant and a scripted read behind them. Hand-built rather than
/// <c>WebApplicationFactory&lt;Program&gt;</c>, so the host never reads the developer's
/// gitignored <c>appsettings.Development.json</c>. The environment defaults to
/// <c>PlatformEnvironments.Test</c>.
/// </summary>
internal sealed class HouseholdApiHost : IAsyncDisposable
{
    /// <summary>The account behind the customer token — the stored fixture's caller.</summary>
    internal static readonly Guid CallerId = ScriptedHouseholdRepository.CallerPersonId;

    /// <summary>The bearer token an authenticated request presents.</summary>
    internal static readonly string BearerToken = SyntheticCustomers.TokenFor(CallerId);

    private static readonly Dictionary<string, string?> Settings = new(StringComparer.Ordinal)
    {
        ["Auth:WebAppUrl"] = "https://app.finobo.test",
    };

    private readonly WebApplication _app;

    private HouseholdApiHost(WebApplication app, ScriptedHouseholdRepository repository, ScriptedEmailClient email)
    {
        _app = app;
        Repository = repository;
        Email = email;
        Client = app.GetTestClient();
    }

    /// <summary>A client bound to this host.</summary>
    internal HttpClient Client { get; }

    /// <summary>What the endpoint reads instead of Postgres.</summary>
    internal ScriptedHouseholdRepository Repository { get; }

    /// <summary>What the endpoint sends invite mail through instead of Resend.</summary>
    internal ScriptedEmailClient Email { get; }

    /// <summary>Every endpoint this host maps — the module's, and nothing else.</summary>
    internal IReadOnlyList<Endpoint> Endpoints =>
        [.. _app.Services.GetRequiredService<EndpointDataSource>().Endpoints];

    /// <summary>Starts the host against the synthetic tenant.</summary>
    /// <param name="environmentName">Another environment where a test depends on it, as the plus-address policy does.</param>
    internal static async Task<HouseholdApiHost> StartAsync(string environmentName = PlatformEnvironments.Test)
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = environmentName });

        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(Settings);

        builder.AddPlatformLogging();
        builder.AddPlatformSentry();
        builder.AddPlatformTrustedProxy();
        builder.AddPlatformRateLimiting();
        builder.AddPlatformErrorHandling();
        builder.AddPlatformOpenApi();
        builder.AddPlatformRequestValidation();
        builder.AddPlatformIdentityAgainstTheSyntheticTenant();
        builder.AddHouseholdModule();

        var repository = new ScriptedHouseholdRepository();
        builder.Services.AddSingleton<IHouseholdRepository>(repository);

        // The invite mail never dials Resend in a test. Auth is what registers IEmailClient
        // on a full host; this host does not add that module.
        var email = new ScriptedEmailClient();
        builder.Services.AddSingleton<IEmailClient>(email);

        // The tenant's metadata documents at the socket, which the issuer validator
        // fetches through IHttpClientFactory; nothing else this host sends is served.
        builder.Services.ConfigureHttpClientDefaults(
            http => http.ConfigurePrimaryHttpMessageHandler(SyntheticCustomers.Serving));

        var app = Build(builder);
        await app.StartAsync();

        return new HouseholdApiHost(app, repository, email);
    }

    /// <summary>A <c>GET /household</c> request carrying the bearer token the scripted provider expects.</summary>
    internal static HttpRequestMessage Authenticated() => Authenticated(HttpMethod.Get, "/household");

    /// <summary>A request to <paramref name="path"/> carrying the bearer token the scripted provider expects.</summary>
    internal static HttpRequestMessage Authenticated(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {BearerToken}");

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

        app.UsePlatformPipeline();
        app.MapHouseholdEndpoints();
        app.MapPlatformNotFound();

        return app;
    }
}
