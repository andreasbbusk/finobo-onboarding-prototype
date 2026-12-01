using FinoboPlatform.Api;
using FinoboPlatform.Api.Auth;
using FinoboPlatform.Api.Errors;
using FinoboPlatform.Api.OpenApi.RequestValidation;
using FinoboPlatform.Api.Telemetry.Logging;
using FinoboPlatform.Api.Telemetry.Sentry;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Probes;
using FinoboPlatform.Core.ServiceTokens;
using FinoboPlatform.Core.ServiceTokens.Interfaces;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>
/// The service-token scheme, the error envelope and request validation over a scripted repository,
/// with no customer tenant, so the scheme is shown to stand on its own.
/// </summary>
internal sealed class ServiceTokenProbeHost : IAsyncDisposable
{
    /// <summary>The plaintext every accepted probe request presents.</summary>
    internal const string HubspotSyncToken = "hubspot-sync-service-token";

    private readonly WebApplication _app;

    private ServiceTokenProbeHost(WebApplication app)
    {
        _app = app;
        Client = app.GetTestClient();
    }

    /// <summary>A client bound to this host.</summary>
    internal HttpClient Client { get; }

    /// <summary>Starts the host over a scripted token store.</summary>
    internal static async Task<ServiceTokenProbeHost> StartAsync(ScriptedServiceTokenRepository repository)
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = PlatformEnvironments.Test });

        builder.WebHost.UseTestServer();
        Wire(builder, repository);

        var app = builder.Build();
        app.UsePlatformErrorHandling();
        app.UsePlatformAuthorization();
        MapProbes(app);
        app.MapPlatformNotFound();

        await app.StartAsync();

        return new ServiceTokenProbeHost(app);
    }

    /// <summary>A scripted repository holding one active token for the one purpose.</summary>
    internal static ScriptedServiceTokenRepository Provisioned() =>
        new ScriptedServiceTokenRepository().Holding(ServiceTokenPurpose.HubspotSync, HubspotSyncToken);

    /// <summary>A request carrying <paramref name="token"/> as a bearer credential.</summary>
    internal static HttpRequestMessage Presenting(HttpMethod method, string path, string token)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {token}");

        return request;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }

    private static void Wire(WebApplicationBuilder builder, ScriptedServiceTokenRepository repository)
    {
        builder.AddPlatformLogging();
        builder.AddPlatformSentry();
        builder.AddPlatformErrorHandling();
        builder.AddPlatformRequestValidation();

        // The generator allows exactly one AddValidation call site per assembly,
        // and ProbeValidation owns it.
        builder.Services.AddProbeValidation();

        builder.AddPlatformIdentity();
        builder.Services.AddScoped<IServiceTokenVerificationStore>(_ => repository);
    }

    /// <summary>
    /// The probe routes, reporting whether an identity was established, so a missing user context is
    /// shown to be the guard's doing.
    /// </summary>
    private static void MapProbes(WebApplication app)
    {
        app.MapGet(ServiceTokenProbes.HubspotSyncProbe, AuthProbes.Identity)
            .RequireServiceToken(ServiceTokenPurpose.HubspotSync);

        app.MapPost(ServiceTokenProbes.BodyProbe, (GuardedBodyProbe body) => Results.Text(body.Email))
            .RequireServiceToken(ServiceTokenPurpose.HubspotSync);

        // The policy without its purpose metadata, which .RequireServiceToken cannot produce;
        // pins that a missing purpose throws, since a default would be a bypass.
        app.MapGet(ServiceTokenProbes.NoPurposeProbe, AuthProbes.Identity)
            .RequireAuthorization(PlatformPolicies.ServiceToken);
    }
}
