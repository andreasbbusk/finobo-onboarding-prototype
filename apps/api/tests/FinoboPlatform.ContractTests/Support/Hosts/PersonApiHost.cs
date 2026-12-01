using FinoboPlatform.Api;
using FinoboPlatform.Api.Auth;
using FinoboPlatform.Api.Errors;
using FinoboPlatform.Api.Modules.Auth;
using FinoboPlatform.Api.Modules.Household;
using FinoboPlatform.Api.Modules.Person;
using FinoboPlatform.Api.OpenApi;
using FinoboPlatform.Api.OpenApi.RequestValidation;
using FinoboPlatform.Api.Telemetry.Logging;
using FinoboPlatform.Api.Telemetry.Sentry;
using FinoboPlatform.ContractTests.Auth;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.Core.Invites.Interfaces;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Core.Modules.Person;
using FinoboPlatform.Core.Modules.Person.Interfaces;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>The real person endpoints and pipeline over a scripted repository; <see cref="AuthGuardContractTests"/> pins the credentials.</summary>
internal sealed class PersonApiHost : IAsyncDisposable
{
    /// <summary>The account the customer token names.</summary>
    internal static readonly Guid CallerId = Guid.Parse("6b1f2ac4-0e2f-4a1e-9a3c-77a5c9b1d0e2");

    /// <summary>The bearer token an authenticated request presents.</summary>
    internal static readonly string BearerToken = SyntheticCustomers.TokenFor(CallerId);

    /// <summary>The stored row every scripted read answers with, Danish so non-ASCII output is exercised.</summary>
    internal static readonly PersonProfile StoredProfile = new()
    {
        Id = Guid.Parse("3f0b6d5a-9d2e-4d55-9f6f-2c9b6a1e4f77"),
        FirstName = "Åse",
        LastName = "Bjørnholm-Ærø",
        Address = "Østerbrogade 1, 3. th",
        ZipCode = 2100,
        City = "København Ø",
        Email = "aase@finobo.dk",
        Phone = "+4520000042",
    };

    private readonly WebApplication _app;

    private PersonApiHost(WebApplication app, ScriptedPersonRepository repository, ScriptedHouseholdRepository household)
    {
        _app = app;
        Repository = repository;
        Household = household;
        Client = app.GetTestClient();
    }

    /// <summary>A client bound to this host.</summary>
    internal HttpClient Client { get; }

    /// <summary>The host's container.</summary>
    internal IServiceProvider Services => _app.Services;

    /// <summary>What the endpoints read and write instead of Postgres.</summary>
    internal ScriptedPersonRepository Repository { get; }

    /// <summary>
    /// What <c>PATCH /person/{id}</c> and the two economy reads go through instead of
    /// Postgres — the household-member patch and the economy reads run through
    /// <c>IHouseholdService</c>, not <see cref="Repository"/>.
    /// </summary>
    internal ScriptedHouseholdRepository Household { get; }

    /// <summary>Every endpoint this host maps — the module's, and nothing else.</summary>
    internal IReadOnlyList<Endpoint> Endpoints =>
        [.. _app.Services.GetRequiredService<EndpointDataSource>().Endpoints];

    /// <summary>Starts the host against the synthetic tenant.</summary>
    internal static async Task<PersonApiHost> StartAsync()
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
        builder.AddPersonModule();
        // Household resolves IEmailClient. Auth owns that registration.
        builder.AddAuthModule();
        builder.AddHouseholdModule();

        var repository = new ScriptedPersonRepository();
        builder.Services.AddSingleton<IPersonRepository>(repository);

        var household = new ScriptedHouseholdRepository();
        builder.Services.AddSingleton<IHouseholdRepository>(household);
        // Confirm asks whether an invite still names the person. None does, so the link is allowed.
        builder.Services.AddSingleton<IInviteeRepository>(new ScriptedInviteeRepository());

        // The tenant's metadata documents at the socket, which the issuer validator
        // fetches through IHttpClientFactory; nothing else this host sends is served.
        builder.Services.ConfigureHttpClientDefaults(
            http => http.ConfigurePrimaryHttpMessageHandler(SyntheticCustomers.Serving));

        var app = Build(builder);
        await app.StartAsync();

        return new PersonApiHost(app, repository, household);
    }

    /// <summary>A request carrying the bearer token the scripted provider expects.</summary>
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

        app.UsePlatformErrorHandling();
        app.UsePlatformAuthorization();
        app.UsePlatformResponseContract();
        app.MapPersonEndpoints();
        app.MapPlatformNotFound();

        return app;
    }
}
