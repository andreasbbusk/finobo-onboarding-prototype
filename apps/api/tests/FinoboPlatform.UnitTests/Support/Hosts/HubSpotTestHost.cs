using System.Net;
using FinoboPlatform.Infrastructure.HubSpot;
using FinoboPlatform.UnitTests.Support.Doubles;
using Microsoft.Extensions.DependencyInjection;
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

    /// <summary>Disposes it async.</summary>
    public ValueTask DisposeAsync() => _provider.DisposeAsync();
}
