using FinoboPlatform.Api;
using FinoboPlatform.Api.Errors;
using FinoboPlatform.Api.Http;
using FinoboPlatform.Api.Http.RateLimiting;
using FinoboPlatform.Api.Http.TrustedProxy;
using FinoboPlatform.Api.Modules.Stub;
using FinoboPlatform.Api.OpenApi;
using FinoboPlatform.Api.OpenApi.RequestValidation;
using FinoboPlatform.Api.Telemetry.Logging;
using FinoboPlatform.Api.Telemetry.Sentry;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Auth.Proofs;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>Every stub endpoint and the guard pipeline, accepting all three credentials a stub can ask for.</summary>
internal sealed class StubApiHost : IAsyncDisposable
{
    private static readonly string BearerToken =
        SyntheticCustomers.TokenFor(Guid.Parse("0d8e5c3a-7b41-4f9e-a2c6-91e4b7d05f38"));

    private readonly WebApplication _app;

    private StubApiHost(WebApplication app)
    {
        _app = app;
        Client = app.GetTestClient();
    }

    /// <summary>A client bound to this host.</summary>
    internal HttpClient Client { get; }

    /// <summary>Starts the host against the synthetic tenant, with a live phone proof.</summary>
    internal static async Task<StubApiHost> StartAsync()
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = PlatformEnvironments.Test });

        builder.WebHost.UseTestServer();

        builder.AddPlatformLogging();
        builder.AddPlatformSentry();
        builder.AddPlatformTrustedProxy();
        builder.AddPlatformRateLimiting();
        builder.AddPlatformErrorHandling();
        builder.AddPlatformOpenApi();
        builder.AddPlatformRequestValidation();
        builder.AddPlatformIdentityAgainstTheSyntheticTenant();

        var proof = new PhoneVerifiedProof("+4522334455", DateTimeOffset.UtcNow.AddMinutes(30));
        builder.Services.AddSingleton<IPhoneVerifiedProofReader>(new ScriptedPhoneVerifiedProofReader(proof));

        // The tenant's metadata documents at the socket, which the issuer validator
        // fetches through IHttpClientFactory; nothing else this host sends is served.
        builder.Services.ConfigureHttpClientDefaults(
            http => http.ConfigurePrimaryHttpMessageHandler(SyntheticCustomers.Serving));

        var app = builder.Build();
        app.UsePlatformPipeline();
        app.MapStubEndpoints();
        app.MapPlatformNotFound();

        await app.StartAsync();

        return new StubApiHost(app);
    }

    /// <summary>A request presenting <paramref name="credential"/>, with a JSON body when one is given.</summary>
    internal static HttpRequestMessage Request(HttpMethod method, string path, string? body, StubCredential credential)
    {
        var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        }

        if (credential == StubCredential.Session)
        {
            request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {BearerToken}");
        }
        else if (credential == StubCredential.PhoneVerifiedProof)
        {
            request.Headers.TryAddWithoutValidation(
                "Cookie",
                $"{OnboardingCookies.PhoneVerified}={ScriptedPhoneVerifiedProofReader.SignedToken}");
        }

        return request;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }
}
