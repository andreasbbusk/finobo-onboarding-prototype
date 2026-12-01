using FinoboPlatform.Api;
using FinoboPlatform.Api.Errors;
using FinoboPlatform.Api.Http.RateLimiting;
using FinoboPlatform.Api.Http.TrustedProxy;
using FinoboPlatform.Api.Modules.Auth;
using FinoboPlatform.Api.OpenApi;
using FinoboPlatform.Api.OpenApi.RequestValidation;
using FinoboPlatform.Api.Telemetry.Logging;
using FinoboPlatform.Api.Telemetry.Sentry;
using FinoboPlatform.ContractTests.Auth;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Email.Interfaces;
using FinoboPlatform.Core.Identity.Interfaces;
using FinoboPlatform.Core.Invites;
using FinoboPlatform.Core.Invites.Interfaces;
using FinoboPlatform.Core.Modules.Auth.Interfaces;
using FinoboPlatform.Core.Modules.Household.Interfaces;
using FinoboPlatform.Core.ServiceTokens;
using FinoboPlatform.Core.ServiceTokens.Interfaces;
using FinoboPlatform.Core.Sms.Interfaces;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.UnitTests.Support.Doubles;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>The real auth endpoints and pipeline over scripted providers; <see cref="AuthGuardContractTests"/> resolves its three policies.</summary>
internal sealed class AuthApiHost : IAsyncDisposable
{
    /// <summary>The plaintext the scripted store holds for <c>hubspot_sync</c>.</summary>
    internal const string ServiceTokenSecret = "hubspot-sync-service-token";

    /// <summary>The address the customer token carries as <c>preferred_username</c>.</summary>
    internal const string CallerEmail = "kunde@finobo.dk";

    /// <summary>The person row's address, deliberately not <see cref="CallerEmail"/> (D149).</summary>
    internal const string PersonRowEmail = "roekket@finobo.dk";

    /// <summary>The person row's phone number, confirmed.</summary>
    internal const string PersonRowPhone = "+4520304050";

    /// <summary>The account the customer token names.</summary>
    internal static readonly Guid CallerId = Guid.Parse("1c3f9d64-4c62-4f5c-8a03-2f9b1e6d7a84");

    /// <summary>The bearer token a session-scoped request presents.</summary>
    internal static readonly string BearerToken = SyntheticCustomers.TokenFor(CallerId, CallerEmail);

    /// <summary>The raw invite token the scripted invite store holds as live.</summary>
    internal const string LiveInviteToken = "a-live-invite-token";

    /// <summary>The invited person's own address, which the invite signup mails its code to.</summary>
    internal const string InviteeEmail = "andreas@gmail.com";

    /// <summary>The invited person the live token names.</summary>
    internal static readonly Guid InviteePersonId = Guid.Parse("dddddddd-dddd-4ddd-8ddd-dddddddddddd");
    /// <summary>The person row the provisioner answers with.</summary>
    internal static readonly Guid PersonId = Guid.Parse("eeeeeeee-eeee-4eee-8eee-eeeeeeeeeeee");

    private static readonly Dictionary<string, string?> Settings = new(StringComparer.Ordinal)
    {
        // Named directly rather than through the development-only fallback, so a host in any
        // environment resolves all three policies for AuthGuardContractTests.
        ["OnboardingProof:Secret"] = "auth-host-onboarding-proof-secret-of-length",
    };

    private readonly WebApplication _app;

    private AuthApiHost(
        WebApplication app,
        ScriptedNativeAuthentication identity,
        ScriptedIdentityAdministration accounts,
        RecordingAnalyticsClient analytics,
        ScriptedServiceTokenRepository serviceTokens,
        AuthPersonSeams people,
        AuthEmailSeams emails,
        AuthPhoneSeams phones)
    {
        _app = app;
        Identity = identity;
        Accounts = accounts;
        Analytics = analytics;
        ServiceTokens = serviceTokens;
        People = people;
        Emails = emails;
        Phones = phones;
        Client = app.GetTestClient();
    }

    /// <summary>A client bound to this host.</summary>
    internal HttpClient Client { get; }

    /// <summary>The host's container.</summary>
    internal IServiceProvider Services => _app.Services;

    /// <summary>What sign-in and refresh reached instead of the tenant's native-auth endpoints.</summary>
    internal ScriptedNativeAuthentication Identity { get; }

    /// <summary>What the directory calls reached instead of app-only Graph.</summary>
    internal ScriptedIdentityAdministration Accounts { get; }

    /// <summary>What the two funnel events were captured against.</summary>
    internal RecordingAnalyticsClient Analytics { get; }

    /// <summary>
    /// What the machine-caller guard read instead of <c>platform.service_token</c>;
    /// its lookup count tells a flood the limiter stopped from one it let through.
    /// </summary>
    internal ScriptedServiceTokenRepository ServiceTokens { get; }

    /// <summary>What the module wrote to <c>platform.person</c> instead of a database.</summary>
    internal AuthPersonSeams People { get; }

    /// <summary>What the three flows wrote to <c>platform.auth_flow</c>, and what the change mailed.</summary>
    internal AuthEmailSeams Emails { get; }

    /// <summary>What the phone change wrote to <c>platform.auth_flow</c>, and what it texted.</summary>
    internal AuthPhoneSeams Phones { get; }

    /// <param name="environmentName"><c>Staging</c> where a test reads log lines, since <c>Test</c> logs nothing.</param>
    /// <param name="logs">A provider to record log entries into.</param>
    internal static async Task<AuthApiHost> StartAsync(
        string environmentName = PlatformEnvironments.Test,
        CapturingLoggerProvider? logs = null)
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = environmentName });

        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(Settings);

        var analytics = new RecordingAnalyticsClient();
        var serviceTokens = new ScriptedServiceTokenRepository()
            .Holding(ServiceTokenPurpose.HubspotSync, ServiceTokenSecret);
        var people = new AuthPersonSeams(
            new ScriptedPersonProvisioner(PersonId),
            new RecordingPersonContactMirror(),
            new ScriptedPersonContactLookup(new PersonContact(PersonRowEmail, PersonRowPhone, PhoneConfirmed: true)),
            new ScriptedRevocationFloor(),
            new ScriptedPersonAccountLookup(new RegisteredPerson(PersonId, CallerId)),
            new ScriptedInviteeRepository(
                LiveInviteToken,
                new Invitee(InviteePersonId, InviteeEmail, "Andreas", HasLogin: false)));
        var identity = new ScriptedNativeAuthentication(
            SyntheticCustomers.Tenant, CallerId, CallerEmail, next: null);
        var accounts = new ScriptedIdentityAdministration();
        var emails = new AuthEmailSeams(
            new ScriptedEmailChangeFlowRepository(),
            new ScriptedEmailClient(),
            new ScriptedSignUpFlowRepository(),
            new ScriptedPasswordResetFlowRepository());
        var phones = new AuthPhoneSeams(new ScriptedPhoneChangeFlowRepository(), new Doubles.ScriptedSmsClient());
        Wire(builder, identity, accounts, analytics, serviceTokens, people, emails, phones);

        if (logs is not null)
        {
            builder.Logging.AddProvider(logs);
        }

        var app = Build(builder);
        await app.StartAsync();

        return new AuthApiHost(app, identity, accounts, analytics, serviceTokens, people, emails, phones);
    }

    /// <summary>A request presenting <paramref name="credential"/>.</summary>
    internal static HttpRequestMessage Requesting(
        HttpMethod method,
        string path,
        string? body,
        AuthCredential credential) => credential switch
        {
            AuthCredential.Session => Authenticated(method, path, body),
            AuthCredential.ServiceToken => Presenting(method, path, ServiceTokenSecret, body),
            _ => Anonymous(method, path, body),
        };

    /// <summary>A request carrying the session bearer token.</summary>
    internal static HttpRequestMessage Authenticated(HttpMethod method, string path, string? body = null) =>
        Presenting(method, path, BearerToken, body);

    /// <summary>A request carrying <paramref name="token"/> as its bearer credential.</summary>
    internal static HttpRequestMessage Presenting(
        HttpMethod method,
        string path,
        string token,
        string? body = null)
    {
        var request = Anonymous(method, path, body);
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {token}");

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

    /// <summary>The same wiring extensions <c>Program.cs</c> calls, plus the eight seams.</summary>
    private static void Wire(
        WebApplicationBuilder builder,
        ScriptedNativeAuthentication identity,
        ScriptedIdentityAdministration accounts,
        RecordingAnalyticsClient analytics,
        ScriptedServiceTokenRepository serviceTokens,
        AuthPersonSeams people,
        AuthEmailSeams emails,
        AuthPhoneSeams phones)
    {
        builder.AddPlatformLogging();
        builder.AddPlatformSentry();
        builder.AddPlatformTrustedProxy();
        builder.AddPlatformRateLimiting();
        builder.AddPlatformErrorHandling();
        builder.AddPlatformOpenApi();
        builder.AddPlatformRequestValidation();
        builder.AddPlatformIdentityAgainstTheSyntheticTenant();
        builder.AddAuthModule();

        builder.Services.AddSingleton<IAnalyticsClient>(analytics);
        builder.Services.AddScoped<IServiceTokenVerificationStore>(_ => serviceTokens);
        builder.Services.AddSingleton<IPersonProvisioner>(people.Provisioner);
        builder.Services.AddSingleton<IPersonContactMirror>(people.Mirror);
        builder.Services.AddSingleton<IPersonContactLookup>(people.Contact);
        builder.Services.AddSingleton<IPersonAccountLookup>(people.Accounts);
        builder.Services.AddSingleton<IInviteeRepository>(people.Invitees);
        builder.Services.AddSingleton<IHouseholdService>(new ScriptedHouseholdService());
        builder.Services.AddSingleton<IIdentityAdministration>(accounts);
        builder.Services.AddSingleton<IEmailChangeFlowRepository>(emails.Flows);
        builder.Services.AddSingleton<ISignUpFlowRepository>(emails.Registrations);
        builder.Services.AddSingleton<IPasswordResetFlowRepository>(emails.Resets);
        builder.Services.AddSingleton<IPhoneChangeFlowRepository>(phones.Flows);
        builder.Services.AddSingleton<ISmsClient>(phones.Sms);

        // After AddAuthModule, whose AddPlatformEmail registered the fail-closed stand-in for a
        // host that configures no key.
        builder.Services.AddSingleton<IEmailClient>(emails.Mail);

        // After AddPlatformIdentityAgainstTheSyntheticTenant, replacing its unrevoked default.
        builder.Services.AddSingleton<IRevocationFloorReader>(people.Floor);
        builder.Services.AddSingleton<IRevocationFloorWriter>(people.Floor);

        // The handler stands in for the socket, so everything above the transport —
        // the client, the resilience pipeline and the classifier — is the real thing.
        builder.Services.ConfigureHttpClientDefaults(
            http => http.ConfigurePrimaryHttpMessageHandler(() => SyntheticCustomers.ServingBefore(identity)));
    }

    private static WebApplication Build(WebApplicationBuilder builder)
    {
        var app = builder.Build();

        // The application's own sequence, so the host measuring the pipeline cannot
        // disagree with it. See PlatformPipeline.
        app.UsePlatformPipeline();
        app.MapAuthEndpoints();
        app.MapPlatformNotFound();

        return app;
    }
}
