using FinoboPlatform.Api;
using FinoboPlatform.Api.Auth;
using FinoboPlatform.Api.Errors;
using FinoboPlatform.Api.Telemetry.Logging;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Probes;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Auth.Proofs;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>The real guard wiring over a probe route, so a test reaches the proof guard without a module behind it.</summary>
internal sealed class AuthProbeHost : IAsyncDisposable
{
    private readonly WebApplication _app;

    private AuthProbeHost(WebApplication app)
    {
        _app = app;
        Client = app.GetTestClient();
    }

    /// <summary>A client bound to this host.</summary>
    internal HttpClient Client { get; }

    /// <param name="proof">What the scripted reader answers for its signed token; null reads every cookie as forged.</param>
    internal static async Task<AuthProbeHost> StartAsync(PhoneVerifiedProof? proof = null)
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = PlatformEnvironments.Test });

        builder.WebHost.UseTestServer();
        builder.AddPlatformLogging();
        builder.AddPlatformErrorHandling();
        builder.AddPlatformIdentity();

        // Scripted so a probe needs no real signature; it replaces whatever AddPlatformIdentity registered.
        builder.Services.AddSingleton<IPhoneVerifiedProofReader>(new ScriptedPhoneVerifiedProofReader(proof));

        var app = builder.Build();
        app.UsePlatformErrorHandling();
        app.UsePlatformAuthorization();
        app.MapGet(AuthProbes.ProofProbe, (IPhoneVerifiedProofContext context) => Results.Text(context.Proof.Phone))
            .RequirePhoneVerifiedProof();
        app.MapPlatformNotFound();

        await app.StartAsync();

        return new AuthProbeHost(app);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }
}
