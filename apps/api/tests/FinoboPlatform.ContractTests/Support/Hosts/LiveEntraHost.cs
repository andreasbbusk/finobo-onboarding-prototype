using FinoboPlatform.Api;
using FinoboPlatform.Api.Auth;
using FinoboPlatform.Api.Errors;
using FinoboPlatform.Api.Modules.Auth;
using FinoboPlatform.Api.OpenApi.RequestValidation;
using FinoboPlatform.Api.Telemetry.Logging;
using FinoboPlatform.Api.Telemetry.Sentry;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Identity.Interfaces;
using FinoboPlatform.Core.Invites.Interfaces;
using FinoboPlatform.Core.Telemetry.Interfaces;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>The auth module against the real dev tenant, with only <c>platform.person</c> stood in for.</summary>
internal sealed class LiveEntraHost : IAsyncDisposable
{
    /// <summary>The address the person row holds.</summary>
    internal const string PersonRowEmail = "row@finobo.test";

    private static Task<int>? _swept;

    private readonly WebApplication _app;

    private LiveEntraHost(WebApplication app, ScriptedRevocationFloor floor)
    {
        _app = app;
        Floor = floor;
        Client = app.GetTestClient();
    }

    /// <summary>Stands in for the revocation floor column.</summary>
    internal ScriptedRevocationFloor Floor { get; }

    /// <summary>A client bound to this host.</summary>
    internal HttpClient Client { get; }

    /// <summary>The host's container.</summary>
    internal IServiceProvider Services => _app.Services;

    /// <summary>Starts the host against the dev tenant, with <paramref name="certificate"/> from the vault.</summary>
    /// <param name="beforeTheGrant">Run once while the first token grant is held, or null to hold none.</param>
    internal static async Task<LiveEntraHost> StartAsync(string certificate, Func<Task>? beforeTheGrant = null)
    {
        await SweptAsync(certificate);

        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = PlatformEnvironments.Test });

        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(LiveTenant.Settings(certificate));
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["OnboardingProof:Secret"] = "live-tenant-onboarding-proof-secret-of-length",
        });

        builder.AddPlatformLogging();
        builder.AddPlatformSentry();
        builder.AddPlatformErrorHandling();
        builder.AddPlatformRequestValidation();
        builder.AddPlatformIdentity();
        builder.AddAuthModule();

        var floor = new ScriptedRevocationFloor();
        Seams(builder.Services, floor);

        if (beforeTheGrant is not null)
        {
            // Over the defaults because the typed client is internal to Infrastructure; the
            // handler picks its request out by path and still sends it on to the tenant.
            builder.Services.AddTransient(_ => new PausingBeforeTheTokenGrant(beforeTheGrant));
            builder.Services.ConfigureHttpClientDefaults(
                http => http.AddHttpMessageHandler<PausingBeforeTheTokenGrant>());
        }

        var app = builder.Build();
        app.UsePlatformErrorHandling();
        app.UsePlatformAuthorization();
        app.MapAuthEndpoints();
        app.MapPlatformNotFound();

        await app.StartAsync();

        return new LiveEntraHost(app, floor);
    }

    /// <summary>Once per process; the live collection runs sequentially, so no lock.</summary>
    private static Task<int> SweptAsync(string certificate) =>
        _swept ??= SweepAsync(certificate);

    private static async Task<int> SweepAsync(string certificate)
    {
        var deleted = await LiveDirectory
            .SweepAsync(LiveDirectory.GraphFor(certificate), DateTimeOffset.UtcNow, CancellationToken.None);

        // D144 keeps addresses out of a transcript.
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"Swept {deleted} account(s) a previous live run left behind.");

        return deleted;
    }

    /// <summary>A request carrying a token the tenant issued.</summary>
    internal static HttpRequestMessage Authenticated(HttpMethod method, string path, string accessToken)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {accessToken}");

        return request;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }

    // Everything that would reach Postgres, and nothing else: the tenant is the subject.
    private static void Seams(IServiceCollection services, ScriptedRevocationFloor floor)
    {
        services.AddSingleton<IRevocationFloorReader>(floor);
        services.AddSingleton<IRevocationFloorWriter>(floor);
        services.AddSingleton<IPersonContactLookup>(
            new ScriptedPersonContactLookup(new PersonContact(PersonRowEmail, Phone: null)));
        services.AddSingleton<IPersonProvisioner>(
            new ScriptedPersonProvisioner(Guid.Parse("eeeeeeee-eeee-4eee-8eee-eeeeeeeeeeee")));
        services.AddSingleton<IPersonContactMirror>(new RecordingPersonContactMirror());
        services.AddSingleton<IAnalyticsClient>(new RecordingAnalyticsClient());
        // Confirm asks whether an invite still names the person. None does, so the link is allowed.
        services.AddSingleton<IInviteeRepository>(new ScriptedInviteeRepository());
    }

    /// <summary>The provider client the API itself would use.</summary>
    internal IIdentityProvider Provider => Services.GetRequiredService<IIdentityProvider>();

    /// <summary>The directory client the API itself would use.</summary>
    internal IIdentityAdministration Directory => Services.GetRequiredService<IIdentityAdministration>();

    /// <summary>The registration client the API itself would use, against the configured tenant.</summary>
    internal IIdentityRegistration Registrations => Services.GetRequiredService<IIdentityRegistration>();

    /// <summary>The password-reset client the API itself would use, against the configured tenant.</summary>
    internal IIdentityPasswordReset Resets => Services.GetRequiredService<IIdentityPasswordReset>();
}
