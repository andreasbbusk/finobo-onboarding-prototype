using FinoboPlatform.Api;
using FinoboPlatform.Api.Auth;
using FinoboPlatform.Api.Errors;
using FinoboPlatform.Api.OpenApi.RequestValidation;
using FinoboPlatform.Api.Telemetry.Logging;
using FinoboPlatform.Api.Telemetry.Sentry;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Probes;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Auth.Proofs;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>
/// A host carrying the guards, the error envelope and request validation, against the
/// synthetic tenant. Validation is wired because the ordering pinned here is guard before schema.
/// </summary>
internal sealed class AuthProbeHost : IAsyncDisposable
{
    /// <summary>The account the customer token names.</summary>
    internal static readonly Guid CallerId = Guid.Parse("1c3f9d64-4c62-4f5c-8a03-2f9b1e6d7a84");

    /// <summary>The address the customer token carries as <c>preferred_username</c>.</summary>
    internal const string CallerEmail = "kunde@finobo.dk";

    /// <summary>The bearer token every authenticated probe request presents.</summary>
    internal static readonly string BearerToken = SyntheticCustomers.TokenFor(CallerId, CallerEmail);

    private readonly WebApplication _app;

    private AuthProbeHost(WebApplication app)
    {
        _app = app;
        Client = app.GetTestClient();
    }

    /// <summary>The revocation floor the requirement reads.</summary>
    internal required ScriptedRevocationFloor Floor { get; init; }

    /// <summary>A client bound to this host.</summary>
    internal HttpClient Client { get; }

    /// <summary>The host's container.</summary>
    internal IServiceProvider Services => _app.Services;

    /// <summary>Everything this host sent over the network past the tenant's metadata.</summary>
    internal required RecordingOutboundRequests Outbound { get; init; }

    /// <summary>Starts the host against the synthetic tenant.</summary>
    /// <param name="staff">True to configure the workforce tenant's section as well.</param>
    internal static async Task<AuthProbeHost> StartAsync(
        PhoneVerifiedProof? proof = null,
        string environmentName = PlatformEnvironments.Test,
        Action<WebApplicationBuilder>? configure = null,
        bool staff = false)
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = environmentName });

        var floor = new ScriptedRevocationFloor();
        var outbound = new RecordingOutboundRequests();

        builder.WebHost.UseTestServer();

        // Before Wire, which registers the schemes from configuration.
        if (staff)
        {
            SyntheticStaff.Configure(builder);
        }

        Wire(builder, proof, floor, outbound);

        if (staff)
        {
            SyntheticStaff.Serve(builder);
        }

        configure?.Invoke(builder);

        var app = builder.Build();
        app.UsePlatformErrorHandling();
        app.UsePlatformAuthorization();
        MapProbes(app);
        app.MapPlatformNotFound();

        await app.StartAsync();

        return new AuthProbeHost(app)
        {
            Floor = floor,
            Outbound = outbound,
        };
    }

    /// <summary>The same wiring extensions <c>Program.cs</c> calls, plus the three seams.</summary>
    private static void Wire(
        WebApplicationBuilder builder,
        PhoneVerifiedProof? proof,
        ScriptedRevocationFloor floor,
        RecordingOutboundRequests outbound)
    {
        builder.AddPlatformLogging();
        builder.AddPlatformSentry();
        builder.AddPlatformErrorHandling();
        builder.AddPlatformRequestValidation();

        // ProbeValidation owns the assembly's one AddValidation call site.
        builder.Services.AddProbeValidation();

        builder.AddPlatformIdentityAgainstTheSyntheticTenant();

        // The proof reader is scripted so a probe needs no real signature, and it
        // overrides whatever AddPlatformIdentity registered.
        builder.Services.AddSingleton<IPhoneVerifiedProofReader>(new ScriptedPhoneVerifiedProofReader(proof));

        // After AddPlatformIdentityAgainstTheSyntheticTenant, so it replaces the unrevoked default.
        builder.Services.AddSingleton<IRevocationFloorReader>(floor);

        // The issuer validator fetches metadata through IHttpClientFactory; anything else a
        // guard reaches is recorded rather than quietly served.
        builder.Services.ConfigureHttpClientDefaults(
            http => http.ConfigurePrimaryHttpMessageHandler(
                () => SyntheticCustomers.ServingBefore(outbound)));
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }

    /// <summary>A request carrying the bearer token the synthetic tenant signed.</summary>
    internal static HttpRequestMessage Authenticated(HttpMethod method, string path) =>
        Presenting(method, path, BearerToken);

    /// <summary>A request carrying <paramref name="token"/> as its bearer credential.</summary>
    internal static HttpRequestMessage Presenting(HttpMethod method, string path, string token)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {token}");

        return request;
    }

    private static void MapProbes(WebApplication app)
    {
        app.MapGet(AuthProbes.AnonymousProbe, AuthProbes.Identity);

        app.MapGet(AuthProbes.CallerProbe, (IAuthContext auth) => Results.Json(View(auth)))
            .RequireAuth();

        app.MapPost(AuthProbes.BodyProbe, (GuardedBodyProbe body) => Results.Text(body.Email))
            .RequireAuth();

        app.MapGet(AuthProbes.ProofProbe, (IPhoneVerifiedProofContext proof) => Results.Text(proof.Proof.Phone))
            .RequirePhoneVerifiedProof();

        app.MapGet(AuthProbes.SessionAndProofProbe, () => Results.Text("ok"))
            .RequireAuth()
            .RequirePhoneVerifiedProof();
    }

    private static CallerView View(IAuthContext auth) => new(
        auth.Caller.User.Id,
        auth.Caller.User.Email,
        auth.Caller.AccessToken);
}
