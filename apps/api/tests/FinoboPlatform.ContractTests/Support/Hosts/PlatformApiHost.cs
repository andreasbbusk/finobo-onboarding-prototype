using System.Collections.ObjectModel;
using System.Text.Json.Nodes;
using FinoboPlatform.Api;
using FinoboPlatform.Api.Configuration;
using FinoboPlatform.Api.OpenApi;
using FinoboPlatform.Api.OpenApi.Document;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>
/// The real application in process. Configuration <c>Program.cs</c> reads before <c>builder.Build()</c>
/// must use <c>UseSetting</c>, because <c>ConfigureAppConfiguration</c> is not applied yet when
/// <c>AddPlatformIdentity</c> runs.
/// </summary>
internal sealed class PlatformApiHost : IAsyncDisposable
{
    private readonly WebApplicationFactory<Program> _factory;

    private PlatformApiHost(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
        Client = factory.CreateClient();
    }

    /// <summary>A client bound to this host.</summary>
    internal HttpClient Client { get; }

    /// <summary>The application's own container.</summary>
    internal IServiceProvider Services => _factory.Services;

    /// <summary>Starts the real application in process.</summary>
    /// <param name="settings">Keys applied with <c>UseSetting</c>, the one form <c>Program.cs</c> reads in time.</param>
    /// <param name="services">Applied to <c>Program.cs</c>'s registrations before the host starts.</param>
    /// <param name="overKestrel">Serves on a loopback port, for what <c>TestServer</c> does not enforce.</param>
    internal static PlatformApiHost Start(
        IReadOnlyDictionary<string, string?>? settings = null,
        string environmentName = PlatformEnvironments.Test,
        Action<IServiceCollection>? services = null,
        bool overKestrel = false)
    {
        var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                Configure(builder, settings, environmentName);

                if (services is not null)
                {
                    builder.ConfigureTestServices(services);
                }
            });

        if (overKestrel)
        {
            factory.UseKestrel(port: 0);
        }

        // The constructor's CreateClient starts the host, so a failed start throws from it.
        try
        {
            return new PlatformApiHost(factory);
        }
        catch
        {
            factory.Dispose();
            throw;
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _factory.DisposeAsync();
    }

    /// <summary>The document this host produces, the one the build writes to <c>apps/api/openapi.json</c>.</summary>
    internal async Task<JsonObject> GetDocumentAsync()
    {
        var provider = _factory.Services.GetRequiredKeyedService<IOpenApiDocumentProvider>(
            PlatformOpenApiStartup.DocumentName);

        var document = await provider.GetOpenApiDocumentAsync(TestContext.Current.CancellationToken);

        return OpenApiDocumentJson.Serialize(document);
    }

    /// <summary>Every endpoint the application maps, described or not.</summary>
    internal IReadOnlyList<Endpoint> Endpoints =>
        [.. _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints];

    private static void Configure(
        IWebHostBuilder builder,
        IReadOnlyDictionary<string, string?>? settings,
        string environmentName)
    {
        builder.UseEnvironment(environmentName);

        // Blanked so an exported KeyVault__Uri cannot fail this suite; UseSetting outranks the environment.
        builder.UseSetting(PlatformConfigurationStartup.VaultAddressKey, string.Empty);

        // Blanked because the factory reads the source project's appsettings.Development.json, whose DSN is the developer's real one.
        builder.UseSetting("Sentry:Dsn", string.Empty);

        foreach (var (key, value) in settings ?? ReadOnlyDictionary<string, string?>.Empty)
        {
            builder.UseSetting(key, value);
        }
    }
}
