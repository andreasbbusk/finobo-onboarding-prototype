using FinoboPlatform.Api;
using FinoboPlatform.Api.Auth;
using FinoboPlatform.Api.Errors;
using FinoboPlatform.Api.Http;
using FinoboPlatform.Api.Http.RateLimiting;
using FinoboPlatform.Api.Http.TrustedProxy;
using FinoboPlatform.Api.Modules.Address;
using FinoboPlatform.Api.Modules.Calculators;
using FinoboPlatform.Api.Modules.Onboarding;
using FinoboPlatform.Api.OpenApi;
using FinoboPlatform.Api.OpenApi.RequestValidation;
using FinoboPlatform.Api.Telemetry.Logging;
using FinoboPlatform.Api.Telemetry.Sentry;
using FinoboPlatform.ContractTests.Auth;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Auth.Proofs;
using FinoboPlatform.Core.HubSpotUpload.Interfaces;
using FinoboPlatform.Core.Modules.Address.Interfaces;
using FinoboPlatform.Core.Modules.Calculators.Interfaces;
using FinoboPlatform.Core.Modules.Calculators.Refinancing.Interfaces;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding.Banks;
using FinoboPlatform.Core.Modules.Onboarding.Banks.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding.Interfaces;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.UnitTests.Support.Examples;
using FinoboPlatform.Infrastructure.Raadtilbolig;
using FinoboPlatform.UnitTests.Support.Doubles;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>The real onboarding endpoints, guards and pipeline over scripted stores; <see cref="OnboardingProofVectorTests"/> pins the proof.</summary>
internal sealed class OnboardingApiHost : IAsyncDisposable
{
    /// <summary>The calculation step.</summary>
    internal const string CalculatePath = "/onboarding/calculate";

    /// <summary>The number the proof cookie carries, and the one the contact sends.</summary>
    internal const string ProofPhone = "+4522334455";

    /// <summary>The secret that lets a request's forwarded client IP stand.</summary>
    internal const string ProxySecret = "onboarding-proxy-secret";

    /// <summary>The person row the provisioner answers with.</summary>
    internal static readonly Guid PersonId = Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa");

    /// <summary>The property the session write answers with.</summary>
    internal static readonly Guid PropertyId = Guid.Parse("bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb");

    /// <summary>The bank list stored by default: one bank whose HubSpot value is its label, and one whose value differs.</summary>
    internal static readonly BankOption[] OfferedBanks =
        [new("Danske Bank", "Danske Bank"), new("SJF Bank", "Sparekassen Sjælland-Fyn")];

    private readonly WebApplication _app;

    private OnboardingApiHost(WebApplication app, OnboardingSeams seams)
    {
        _app = app;
        Seams = seams;
        RaadtilboligOptions = app.Services.GetRequiredService<RaadtilboligOptions>();
        Client = app.GetTestClient();
    }

    /// <summary>A client bound to this host.</summary>
    internal HttpClient Client { get; }

    /// <summary>Everything this host scripted, read through the properties below.</summary>
    private OnboardingSeams Seams { get; }

    /// <inheritdoc cref="OnboardingSeams.OnboardingRepository"/>
    internal ScriptedOnboardingRepository OnboardingRepository => Seams.OnboardingRepository;

    /// <inheritdoc cref="OnboardingSeams.People"/>
    internal ScriptedPersonProvisioner People => Seams.People;

    /// <inheritdoc cref="OnboardingSeams.Households"/>
    internal ScriptedHouseholdRepository Households => Seams.Households;

    /// <inheritdoc cref="OnboardingSeams.Calculator"/>
    internal RecordingCalculatorRunner Calculator => Seams.Calculator;

    /// <inheritdoc cref="OnboardingSeams.Market"/>
    internal ScriptedMarketAssumptionsSource Market => Seams.Market;

    /// <inheritdoc cref="OnboardingSeams.Analytics"/>
    internal RecordingAnalyticsClient Analytics => Seams.Analytics;

    /// <inheritdoc cref="OnboardingSeams.Issues"/>
    internal RecordingIssueReporter Issues => Seams.Issues;

    /// <inheritdoc cref="OnboardingSeams.HubSpotUpload"/>
    internal RecordingHubSpotUpload HubSpotUpload => Seams.HubSpotUpload;

    /// <inheritdoc cref="OnboardingSeams.AddressProvider"/>
    internal ScriptedAddressProvider AddressProvider => Seams.AddressProvider;

    /// <inheritdoc cref="OnboardingSeams.EnrichmentCache"/>
    internal ScriptedEnrichmentCache EnrichmentCache => Seams.EnrichmentCache;

    /// <summary>The provider settings the calculation takes its facts lookup's timeout from.</summary>
    internal RaadtilboligOptions RaadtilboligOptions { get; }

    /// <inheritdoc cref="OnboardingSeams.Logs"/>
    internal CapturingLoggerProvider Logs => Seams.Logs;

    /// <inheritdoc cref="OnboardingSeams.Banks"/>
    internal ScriptedBankRepository Banks => Seams.Banks;

    /// <inheritdoc cref="OnboardingSeams.BankSource"/>
    internal ScriptedBankSource BankSource => Seams.BankSource;

    /// <param name="proof">The proof for <see cref="ScriptedPhoneVerifiedProofReader.SignedToken"/>; null reads every cookie as forged.</param>
    /// <param name="guarded">False to build the pipeline without <c>UsePlatformAuthorization()</c>, as a mis-composed host would.</param>
    /// <param name="bankSource">Replaces <see cref="BankSource"/>, for a test that reads through the real source.</param>
    internal static async Task<OnboardingApiHost> StartAsync(
        PhoneVerifiedProof? proof = null,
        bool guarded = true,
        string environmentName = PlatformEnvironments.Test,
        IBankSource? bankSource = null)
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = environmentName });

        builder.WebHost.UseTestServer();

        var seams = new OnboardingSeams(
            new ScriptedOnboardingRepository(),
            new ScriptedPersonProvisioner(PersonId),
            new ScriptedHouseholdRepository(),
            new RecordingCalculatorRunner(),
            new ScriptedMarketAssumptionsSource(SpecExample.Market),
            new RecordingAnalyticsClient(),
            new RecordingIssueReporter(),
            new RecordingHubSpotUpload(),
            new ScriptedAddressProvider(),
            new ScriptedEnrichmentCache(),
            new CapturingLoggerProvider(),
            // Never stale, so a host that is not about the bank list never refreshes it, whatever the time.
            new ScriptedBankRepository { Stored = new StoredBanks(OfferedBanks, DateTimeOffset.MaxValue) },
            new ScriptedBankSource());

        Wire(builder, seams, proof ?? LiveProof(), bankSource ?? seams.BankSource);

        var app = Build(builder, guarded);
        await app.StartAsync();

        return new OnboardingApiHost(app, seams);
    }

    /// <summary>A proof for <see cref="ProofPhone"/> that is still live.</summary>
    internal static PhoneVerifiedProof LiveProof() =>
        new(ProofPhone, DateTimeOffset.UtcNow.AddMinutes(30));

    /// <summary>A request carrying the phone-verified proof cookie.</summary>
    /// <param name="token">The cookie value; the scripted proof's by default.</param>
    internal static HttpRequestMessage Proved(
        HttpMethod method,
        string path,
        string? body,
        string token = ScriptedPhoneVerifiedProofReader.SignedToken)
    {
        var request = Anonymous(method, path, body);
        request.Headers.TryAddWithoutValidation("Cookie", $"{OnboardingCookies.PhoneVerified}={token}");

        return request;
    }

    /// <summary>A request with no credential at all.</summary>
    internal static HttpRequestMessage Anonymous(HttpMethod method, string path, string? body = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        }

        return request;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }

    /// <summary>The wiring <c>Program.cs</c> calls, then the seams, so the last registration replaces the module's.</summary>
    private static void Wire(WebApplicationBuilder builder, OnboardingSeams seams, PhoneVerifiedProof? proof, IBankSource bankSource)
    {
        builder.AddPlatformLogging();
        builder.Logging.AddProvider(seams.Logs);
        builder.Logging.AddFilter<CapturingLoggerProvider>(category: null, LogLevel.Information);
        builder.AddPlatformSentry();
        builder.Configuration[$"{TrustedProxyOptions.SectionName}:{nameof(TrustedProxyOptions.Secret)}"] = ProxySecret;
        builder.AddPlatformTrustedProxy();
        builder.AddPlatformRateLimiting();
        builder.AddPlatformErrorHandling();
        builder.AddPlatformOpenApi();
        builder.AddPlatformRequestValidation();
        builder.AddPlatformIdentity();
        builder.AddOnboardingModule(databaseRegistered: false);

        // The calculation runs the calculator module's Director and reads property facts through the address module.
        builder.AddCalculatorsModule();
        builder.AddAddressModule();

        builder.Services.AddSingleton<IAnalyticsClient>(seams.Analytics);
        builder.Services.AddSingleton<IIssueReporter>(seams.Issues);
        builder.Services.AddSingleton<IHubSpotUpload>(seams.HubSpotUpload);
        builder.Services.AddSingleton<IAddressProvider>(seams.AddressProvider);
        builder.Services.AddSingleton<IEnrichmentCache>(seams.EnrichmentCache);
        builder.Services.AddSingleton<IBankRepository>(seams.Banks);
        builder.Services.AddSingleton(bankSource);
        builder.Services.AddSingleton<IHouseholdRepository>(seams.Households);
        builder.Services.AddSingleton<IOnboardingRepository>(seams.OnboardingRepository);
        builder.Services.AddSingleton<IPersonProvisioner>(seams.People);
        builder.Services.AddSingleton<ICalculatorRunner>(seams.Calculator);
        builder.Services.AddSingleton<IMarketAssumptionsSource>(seams.Market);
        builder.Services.AddSingleton<IPhoneVerifiedProofReader>(new ScriptedPhoneVerifiedProofReader(proof));
    }

    private static WebApplication Build(WebApplicationBuilder builder, bool guarded)
    {
        var app = builder.Build();

        app.UsePlatformTrustedProxy();
        app.UsePlatformErrorHandling();
        app.UsePlatformRateLimiting();

        if (guarded)
        {
            app.UsePlatformAuthorization();
            app.UsePlatformAccountRateLimiting();
        }
        else
        {
            app.UseRouting();
        }

        app.UsePlatformResponseContract();
        app.MapOnboardingEndpoints();
        app.MapPlatformNotFound();

        return app;
    }
}
