using FinoboPlatform.Api;
using FinoboPlatform.Api.Auth;
using FinoboPlatform.Api.Errors;
using FinoboPlatform.Api.Modules.Dashboard;
using FinoboPlatform.Api.OpenApi;
using FinoboPlatform.Api.OpenApi.RequestValidation;
using FinoboPlatform.Api.Telemetry.Logging;
using FinoboPlatform.Api.Telemetry.Sentry;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.Core.Modules.Dashboard.Interfaces;
using FinoboPlatform.Core.Modules.Loans.Interfaces;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>The real dashboard endpoint and pipeline over a scripted read, pinned to <c>Test</c> so local settings stay out.</summary>
internal sealed class DashboardApiHost : IAsyncDisposable
{
    /// <summary>The account the customer token names.</summary>
    internal static readonly Guid CallerId = Guid.Parse("2c7a4e90-3f61-4d2a-9b18-5e0c7a63f412");

    /// <summary>The bearer token an authenticated request presents.</summary>
    internal static readonly string BearerToken = SyntheticCustomers.TokenFor(CallerId);

    private readonly WebApplication _app;

    private DashboardApiHost(
        WebApplication app,
        ScriptedDashboardRepository dashboardRepository,
        ScriptedLoanRepository loanRepository)
    {
        _app = app;
        DashboardRepository = dashboardRepository;
        LoanRepository = loanRepository;
        Client = app.GetTestClient();
    }

    /// <summary>A client bound to this host.</summary>
    internal HttpClient Client { get; }

    /// <summary>What the endpoint reads goals and valuations from instead of Postgres.</summary>
    internal ScriptedDashboardRepository DashboardRepository { get; }

    /// <summary>What it reads loans from instead of Postgres.</summary>
    internal ScriptedLoanRepository LoanRepository { get; }

    /// <summary>Starts the host against the synthetic tenant.</summary>
    internal static async Task<DashboardApiHost> StartAsync()
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = PlatformEnvironments.Test });

        builder.WebHost.UseTestServer();

        builder.AddPlatformLogging();
        builder.AddPlatformSentry();
        builder.AddPlatformErrorHandling();
        builder.AddPlatformOpenApi();
        builder.AddPlatformRequestValidation();
        builder.AddPlatformIdentityAgainstTheSyntheticTenant();
        builder.AddDashboardModule();

        var dashboardRepository = new ScriptedDashboardRepository();
        var loanRepository = new ScriptedLoanRepository();
        builder.Services.AddSingleton<IDashboardRepository>(dashboardRepository);
        builder.Services.AddSingleton<ILoanRepository>(loanRepository);

        // The tenant's metadata documents at the socket, which the issuer validator
        // fetches through IHttpClientFactory; nothing else this host sends is served.
        builder.Services.ConfigureHttpClientDefaults(
            http => http.ConfigurePrimaryHttpMessageHandler(SyntheticCustomers.Serving));

        var app = Build(builder);
        await app.StartAsync();

        return new DashboardApiHost(app, dashboardRepository, loanRepository);
    }

    /// <summary>A request carrying the bearer token the scripted provider expects.</summary>
    internal static HttpRequestMessage Authenticated()
    {
        var request = Anonymous();
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {BearerToken}");

        return request;
    }

    /// <summary>A request with no credential at all.</summary>
    internal static HttpRequestMessage Anonymous() =>
        new(HttpMethod.Get, "/dashboard");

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
        app.UsePlatformAuthorization();
        app.UsePlatformResponseContract();
        app.MapDashboardEndpoints();
        app.MapPlatformNotFound();

        return app;
    }
}
