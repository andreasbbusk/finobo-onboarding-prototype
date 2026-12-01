using System.Globalization;
using FinoboPlatform.Api;
using FinoboPlatform.Api.Auth;
using FinoboPlatform.Api.Database;
using FinoboPlatform.Api.Errors;
using FinoboPlatform.Api.Http;
using FinoboPlatform.Api.Http.TrustedProxy;
using FinoboPlatform.Api.Modules.Address;
using FinoboPlatform.Api.Modules.Calculators;
using FinoboPlatform.Api.Modules.Onboarding;
using FinoboPlatform.Api.OpenApi;
using FinoboPlatform.Api.OpenApi.RequestValidation;
using FinoboPlatform.Api.Telemetry;
using FinoboPlatform.Api.Telemetry.Logging;
using FinoboPlatform.Api.Telemetry.Sentry;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Auth.Proofs;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>The real onboarding endpoints against real Postgres.</summary>
internal sealed class LiveOnboardingHost : IAsyncDisposable
{
    /// <summary>
    /// The proof secret this host signs with: a fixed string that only ever signs tokens this
    /// process mints for itself.
    /// </summary>
    private const string ProofSecret = "integration-harness-onboarding-proof-secret";

    /// <summary>Distinct per subject, so two cases in one collection never share a number.</summary>
    private static int _phoneSequence;

    private readonly WebApplication _app;

    private LiveOnboardingHost(WebApplication app)
    {
        _app = app;
        Client = app.GetTestClient();
    }

    /// <summary>An in-memory client over the running host.</summary>
    internal HttpClient Client { get; }

    /// <summary>The host's own container, for reaching a service the endpoints use.</summary>
    internal IServiceProvider Services => _app.Services;

    /// <summary>Starts the host against the fixture's database.</summary>
    /// <param name="settings">Configuration over the host's own, such as a market to calculate with.</param>
    /// <param name="services">Registrations over the modules', such as a provider stood in for.</param>
    internal static async Task<LiveOnboardingHost> StartAsync(
        PlatformDatabaseFixture database,
        IReadOnlyDictionary<string, string?>? settings = null,
        Action<IServiceCollection>? services = null)
    {
        ArgumentNullException.ThrowIfNull(database);

        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = PlatformEnvironments.Test });

        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(Settings(database));
        builder.Configuration.AddInMemoryCollection(settings ?? new Dictionary<string, string?>());

        builder.AddPlatformLogging();
        builder.AddPlatformSentry();
        builder.AddPlatformAnalytics();
        builder.AddPlatformTrustedProxy();
        builder.AddPlatformErrorHandling();
        builder.AddPlatformOpenApi();
        builder.AddPlatformRequestValidation();
        builder.AddPlatformIdentity();
        var databaseRegistered = builder.AddPlatformDatabase();

        builder.AddCalculatorsModule();
        builder.AddOnboardingModule(databaseRegistered);
        builder.AddAddressModule();

        services?.Invoke(builder.Services);

        var app = Build(builder);
        await app.StartAsync();

        return new LiveOnboardingHost(app);
    }

    /// <summary>A Danish mobile number no other subject in the collection holds.</summary>
    internal static string NextPhone() =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"+4531{Interlocked.Increment(ref _phoneSequence):D6}");

    /// <summary>An address no other subject holds.</summary>
    internal static string NextEmail() => $"{Guid.NewGuid():N}@example.com";

    /// <summary>
    /// A genuinely signed phone-verified cookie for <paramref name="phone"/>, minted through
    /// the host's own codec — a token nothing signed would leave the one credential the
    /// endpoint takes untested.
    /// </summary>
    /// <param name="expiresAt">When the proof expires; half an hour from now by default.</param>
    internal HttpRequestMessage Proved(
        HttpMethod method,
        string path,
        string phone,
        string? body,
        DateTimeOffset? expiresAt = null)
    {
        var token = Services
            .GetRequiredService<IPhoneVerifiedProofWriter>()
            .Write(new PhoneVerifiedProof(phone, expiresAt ?? DateTimeOffset.UtcNow.AddMinutes(30)));

        var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        }

        // Percent-encoded, which is what apps/web sends: the payload is JSON and carries `"`,
        // `,` and the number's leading `+`, none of which a cookie value may contain raw.
        request.Headers.TryAddWithoutValidation(
            "Cookie",
            $"{OnboardingCookies.PhoneVerified}={Uri.EscapeDataString(token)}");

        return request;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }

    private static Dictionary<string, string?> Settings(PlatformDatabaseFixture database) =>
        new(StringComparer.Ordinal)
        {
            ["ConnectionStrings:Platform"] = database.ApplicationConnectionString,
            ["OnboardingProof:Secret"] = ProofSecret,
        };

    private static WebApplication Build(WebApplicationBuilder builder)
    {
        var app = builder.Build();

        app.UsePlatformErrorHandling();
        app.UsePlatformAuthorization();
        app.UsePlatformResponseContract();
        app.MapOnboardingEndpoints();
        app.MapPlatformNotFound();

        return app;
    }
}
