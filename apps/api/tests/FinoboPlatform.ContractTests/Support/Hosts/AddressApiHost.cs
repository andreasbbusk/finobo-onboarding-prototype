using FinoboPlatform.Api;
using FinoboPlatform.Api.Errors;
using FinoboPlatform.Api.Modules.Address;
using FinoboPlatform.Api.Modules.Onboarding;
using FinoboPlatform.Api.OpenApi;
using FinoboPlatform.Api.OpenApi.RequestValidation;
using FinoboPlatform.Api.Telemetry.Logging;
using FinoboPlatform.Api.Telemetry.Sentry;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.Core.Modules.Address.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding.Banks.Interfaces;
using FinoboPlatform.Core.Telemetry.Interfaces;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>
/// The real address endpoints and contract pipeline over a scripted provider, cache, bank list and issue reporter, hand-built
/// because <c>WebApplicationFactory</c> configures too late to supply an <see cref="IEnrichmentCache"/>.
/// No limiter, so a sixteen-request test does not depend on suite order.
/// </summary>
internal sealed class AddressApiHost : IAsyncDisposable
{
    private readonly WebApplication _app;

    private AddressApiHost(
        WebApplication app,
        ScriptedAddressProvider provider,
        ScriptedEnrichmentCache cache,
        ScriptedBankRepository banks,
        RecordingIssueReporter issues)
    {
        _app = app;
        Provider = provider;
        Cache = cache;
        Banks = banks;
        Issues = issues;
        Client = app.GetTestClient();
    }

    /// <summary>A client bound to this host.</summary>
    internal HttpClient Client { get; }

    /// <summary>The host's container.</summary>
    internal IServiceProvider Services => _app.Services;

    /// <summary>What the endpoints call instead of Raadtilbolig.</summary>
    internal ScriptedAddressProvider Provider { get; }

    /// <summary>What the endpoints read and write instead of Postgres.</summary>
    internal ScriptedEnrichmentCache Cache { get; }

    /// <summary>The bank list enrich suggests from; empty unless a test stocks it.</summary>
    internal ScriptedBankRepository Banks { get; }

    /// <summary>What the endpoints report instead of Sentry.</summary>
    internal RecordingIssueReporter Issues { get; }

    /// <summary>Starts the host, with the provider, the cache and the bank list scripted and the issues recorded.</summary>
    /// <param name="services">Applied after the host's own registrations, so a test can capture what reaches Sentry.</param>
    internal static async Task<AddressApiHost> StartAsync(Action<IServiceCollection>? services = null)
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = PlatformEnvironments.Test });

        builder.WebHost.UseTestServer();

        builder.AddPlatformLogging();
        builder.AddPlatformSentry();
        builder.AddPlatformErrorHandling();
        builder.AddPlatformOpenApi();
        builder.AddPlatformRequestValidation();

        // Enrich suggests the bank through the bank list the onboarding module registers.
        builder.AddOnboardingModule(databaseRegistered: false);
        builder.AddAddressModule();

        var provider = new ScriptedAddressProvider();
        var cache = new ScriptedEnrichmentCache();
        var banks = new ScriptedBankRepository();
        var issues = new RecordingIssueReporter();

        builder.Services.AddSingleton<IAddressProvider>(provider);
        builder.Services.AddSingleton<IEnrichmentCache>(cache);
        builder.Services.AddSingleton<IBankRepository>(banks);
        builder.Services.AddSingleton<IIssueReporter>(issues);
        services?.Invoke(builder.Services);

        var app = Build(builder);
        await app.StartAsync();

        return new AddressApiHost(app, provider, cache, banks, issues);
    }

    /// <summary>A JSON request against the enrichment endpoint.</summary>
    internal static HttpRequestMessage Post(string path, string body) =>
        new(HttpMethod.Post, path)
        {
            Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json"),
        };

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
        app.MapAddressEndpoints();
        app.MapPlatformNotFound();

        return app;
    }
}
