using System.Globalization;
using System.Net;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.HubSpotUpload;
using FinoboPlatform.HubSpotUpload.HubSpot;
using FinoboPlatform.HubSpotUpload.ServiceBus;
using FinoboPlatform.Infrastructure.HubSpot;
using FinoboPlatform.Infrastructure.Meetings;
using FinoboPlatform.UnitTests.Support.Doubles;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.UnitTests.Support.Hosts;

/// <summary>
/// The HubSpot transport as the application registers it, with a scripted handler at the socket. Only the real
/// registration puts the portal guard, the retry and the deadline between the transport and the handler.
/// </summary>
internal sealed class HubSpotTestHost : IDisposable, IAsyncDisposable
{
    /// <summary>The access token the transport is configured with.</summary>
    internal const string AccessToken = "test-token";

    /// <summary>The portal the transport is configured for, the sandbox's.</summary>
    internal const string PortalId = "149544227";

    /// <summary>A portal the token must never be let through to, production's.</summary>
    internal const string OtherPortalId = "144844872";

    /// <summary>Where the portal guard asks which portal the token belongs to.</summary>
    internal const string AccountDetailsUrl = "https://api.hubapi.com/account-info/2026-03/details";

    /// <summary>The <c>maxDeliveryCount</c> the test queue is configured with.</summary>
    internal const int MaxDeliveryCount = 6;

    private readonly ServiceProvider _provider;

    private HubSpotTestHost(ServiceProvider provider, RecordingHttpHandler handler)
    {
        _provider = provider;
        Handler = handler;
    }

    /// <summary>Every request that reached the socket, the portal check included.</summary>
    internal RecordingHttpHandler Handler { get; }

    /// <summary>The transport, through whichever pipeline the options produced.</summary>
    internal HubSpotTransport Transport => _provider.GetRequiredService<HubSpotTransport>();

    /// <summary>Every request other than the portal check.</summary>
    internal IReadOnlyList<RecordedRequest> Calls =>
        [.. Handler.Requests.Where(request => request.Uri.AbsoluteUri != AccountDetailsUrl)];

    /// <summary>How many times the portal guard asked HubSpot.</summary>
    internal int PortalChecks => Handler.Requests.Count(request => request.Uri.AbsoluteUri == AccountDetailsUrl);

    /// <summary>The upload's settlement, on a host from <see cref="Uploading"/>.</summary>
    internal ServiceBusSettlement Settlement => _provider.GetRequiredService<ServiceBusSettlement>();

    /// <summary>The upload's processor, on a host from <see cref="Uploading"/>; dispose the host async after it.</summary>
    internal ServiceBusUploadProcessor Processor =>
        _provider.GetServices<IHostedService>().OfType<ServiceBusUploadProcessor>().Single();

    /// <summary>The call budget the upload and the consultant sync share, on a host from <see cref="Uploading"/> or <see cref="Syncing"/>.</summary>
    internal HubSpotCallBudget Budget => _provider.GetRequiredService<HubSpotCallBudget>();

    /// <summary>The consultant sync, on a host from <see cref="Syncing"/>; dispose the host async after it.</summary>
    internal ConsultantSync ConsultantSync =>
        _provider.GetServices<IHostedService>().OfType<ConsultantSync>().Single();

    /// <summary>
    /// A host over the real registration with zero retry delay: the tests count attempts, and the backoff
    /// between them is Polly's to prove.
    /// </summary>
    /// <param name="handler">Stands in for HubSpot's socket, whichever pipeline is registered.</param>
    /// <param name="configure">Applied after the defaults, so a test can drop the token or the portal.</param>
    /// <param name="guardLogger">Collects what the portal guard logs.</param>
    /// <param name="standInLogger">Collects what the development stand-in logs.</param>
    /// <param name="register">Registers what a test builds over the transport.</param>
    internal static HubSpotTestHost With(
        RecordingHttpHandler handler,
        Action<HubSpotOptions>? configure = null,
        RecordingLogger<HubSpotPortalGuard>? guardLogger = null,
        RecordingLogger<LoggingHubSpotHandler>? standInLogger = null,
        Action<IServiceCollection>? register = null)
    {
        var options = new HubSpotOptions
        {
            AccessToken = AccessToken,
            PortalId = PortalId,
            RetryDelay = TimeSpan.Zero,
        };

        configure?.Invoke(options);

        var services = new ServiceCollection().AddLogging();

        if (guardLogger is not null)
        {
            services.AddSingleton<ILogger<HubSpotPortalGuard>>(guardLogger);
        }

        if (standInLogger is not null)
        {
            services.AddSingleton<ILogger<LoggingHubSpotHandler>>(standInLogger);
        }

        services.AddPlatformHubSpot(options);

        register?.Invoke(services);
        services.ConfigureHttpClientDefaults(builder => builder.ConfigurePrimaryHttpMessageHandler(() => handler));

        // Validated as a Development host is, so a registration only a live run would reject fails here.
        var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        return new HubSpotTestHost(provider, handler);
    }

    /// <summary>The upload as <c>AddHubSpotUpload</c> registers it over the transport; its processor is never started.</summary>
    /// <param name="logger">Collects what the settlement logs.</param>
    /// <param name="clock">What the settlement backs off on; the system clock by default.</param>
    /// <param name="issues">Collects the issues the upload raises.</param>
    /// <param name="consultants">The consultant table the owner lookup reads and writes; an empty one by default.</param>
    internal static HubSpotTestHost Uploading(
        RecordingHttpHandler handler,
        RecordingLogger<ServiceBusSettlement> logger,
        TimeProvider? clock = null,
        RecordingIssueReporter? issues = null,
        ScriptedFinoboConsultantRepository? consultants = null) =>
        WithUpload(
            handler,
            graphSettings: [],
            services => services
                .AddSingleton<ILogger<ServiceBusSettlement>>(logger)
                .AddSingleton(clock ?? TimeProvider.System)
                .AddSingleton<IIssueReporter>(issues ?? new RecordingIssueReporter())
                .AddSingleton<IFinoboConsultantRepository>(consultants ?? new ScriptedFinoboConsultantRepository()));

    /// <summary>The upload as <c>AddHubSpotUpload</c> registers it with both Graph keys set, so with the consultant sync, never started.</summary>
    /// <param name="scheduler">Lists the group's members.</param>
    internal static HubSpotTestHost Syncing(
        RecordingHttpHandler handler,
        IMeetingScheduler scheduler,
        ScriptedFinoboConsultantRepository consultants,
        RecordingIssueReporter issues,
        TimeProvider clock,
        bool activateConsultants = false,
        RecordingLogger<ConsultantSync>? logger = null) =>
        WithUpload(
            handler,
            new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [$"{MeetingsGraphOptions.SectionName}:{nameof(MeetingsGraphOptions.ManagedIdentityClientId)}"] = "4b2f1c0e-5d6a-4e7b-8c9d-0a1b2c3d4e5f",
                [$"{MeetingsGraphOptions.SectionName}:{nameof(MeetingsGraphOptions.ConsultantGroupId)}"] = "8f6c1e52-3a4b-4c7d-9e0f-112233445566",
                [$"{MeetingsGraphOptions.SectionName}:{nameof(MeetingsGraphOptions.ActivateConsultants)}"] = activateConsultants.ToString(),
            },
            services => services
                .AddSingleton<ILogger<ConsultantSync>>(logger ?? new RecordingLogger<ConsultantSync>())
                .AddSingleton(scheduler)
                .AddSingleton(clock)

                // Scoped, as the application registers them, so a sync that takes either from the root fails here.
                .AddScoped<IIssueReporter>(_ => issues)
                .AddScoped<IFinoboConsultantRepository>(_ => consultants));

    /// <summary>A host over <c>AddHubSpotUpload</c> with a test queue, <paramref name="graphSettings"/> and what <paramref name="register"/> adds first.</summary>
    private static HubSpotTestHost WithUpload(
        RecordingHttpHandler handler,
        Dictionary<string, string?> graphSettings,
        Action<IServiceCollection> register) =>
        With(
            handler,
            register: services =>
            {
                register(services);

                // Ahead of the upload's own, so the dead-letter purge resolves without a Sentry hub.
                services.AddSingleton<ICronMonitor>(new RecordingCronMonitor());
                services.AddHubSpotUpload(
                    new ConfigurationBuilder()
                        .AddInMemoryCollection(new Dictionary<string, string?>(graphSettings, StringComparer.Ordinal)
                        {
                            ["HubSpotUpload:ServiceBusNamespace"] = "sbns-test-platform-finobo.servicebus.windows.net",
                            ["HubSpotUpload:QueueName"] = "sbq-hubspot-upload",
                            ["HubSpotUpload:MaxDeliveryCount"] = MaxDeliveryCount.ToString(CultureInfo.InvariantCulture),
                        })
                        .Build(),
                    new ScriptedCredential("token"),
                    hubSpotTransportRegistered: true);
            });

    /// <summary>A handler that names <paramref name="portalId"/> as the token's portal and answers every call the same way.</summary>
    internal static RecordingHttpHandler Answering(
        HttpStatusCode status,
        string body,
        string portalId = PortalId) =>
        ConfirmingThen((_, _) => Task.FromResult(RecordingHttpHandler.Response(status, body)), portalId);

    /// <summary>A handler that names <paramref name="portalId"/> as the token's portal and leaves every call to <paramref name="respond"/>.</summary>
    internal static RecordingHttpHandler ConfirmingThen(
        Func<RecordedRequest, CancellationToken, Task<HttpResponseMessage>> respond,
        string portalId = PortalId) =>
        new((request, token) => request.Uri.AbsoluteUri == AccountDetailsUrl
            ? Task.FromResult(RecordingHttpHandler.Response(HttpStatusCode.OK, AccountDetails(portalId)))
            : respond(request, token));

    /// <summary>The account-info body for <paramref name="portalId"/>, in HubSpot's documented shape.</summary>
    internal static string AccountDetails(string portalId) =>
        $$"""
        {"portalId":{{portalId}},"accountType":"SANDBOX","timeZone":"Europe/Copenhagen",
         "companyCurrency":"DKK","additionalCurrencies":[],"utcOffset":"+02:00",
         "utcOffsetMilliseconds":7200000,"uiDomain":"app-eu1.hubspot.com","dataHostingLocation":"eu1"}
        """;

    /// <summary>Disposes the container the transport came from.</summary>
    public void Dispose() => _provider.Dispose();

    /// <summary>Disposes it async, as the Service Bus client behind <see cref="Processor"/> requires.</summary>
    public ValueTask DisposeAsync() => _provider.DisposeAsync();
}
