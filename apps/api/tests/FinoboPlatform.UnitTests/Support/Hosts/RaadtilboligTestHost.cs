using System.Collections.Concurrent;
using System.Net;
using FinoboPlatform.Core;
using FinoboPlatform.Core.Modules.Address.Interfaces;
using FinoboPlatform.Core.Modules.Calculators.Refinancing.Interfaces;
using FinoboPlatform.Infrastructure.Calculators;
using FinoboPlatform.Infrastructure.Raadtilbolig;
using FinoboPlatform.Infrastructure.Raadtilbolig.Rates;
using FinoboPlatform.UnitTests.Support.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.UnitTests.Support.Hosts;

/// <summary>
/// The address provider and the rates market as the application registers them, with a scripted handler at the socket.
/// Only the real registration makes the token holder a singleton and gives Cognito its own client
/// without retries, which keeps its <c>POST</c> from being repeated.
/// </summary>
internal sealed class RaadtilboligTestHost : IDisposable
{
    /// <summary>Where the scripted Cognito lives.</summary>
    internal const string TokenUrl = "https://auth.example.com/oauth2/token";

    /// <summary>The Cognito client id the provider is configured with.</summary>
    internal const string ClientId = "client-id";

    /// <summary>The Cognito client secret the provider is configured with.</summary>
    internal const string ClientSecret = "client-secret";

    /// <summary>The token answer the scripted Cognito gives unless a test scripts its own.</summary>
    internal const string IssuedToken = """{"access_token":"test-token","expires_in":3600}""";

    /// <summary>The API root, so a test can assert on the whole URL a call produced.</summary>
    internal static readonly Uri BaseAddress = new("https://api.raadtilbolig.dk/");

    /// <summary>The rates budget a test runs with unless it sets its own, as long as the shipped one.</summary>
    private static readonly TimeSpan DefaultRatesTimeout = Timeouts.RaadtilboligRates;

    private readonly ServiceProvider _provider;

    /// <summary>Every scope <see cref="Resolve{T}"/> opened, so the host can close them.</summary>
    private readonly ConcurrentBag<IServiceScope> _scopes = [];

    private RaadtilboligTestHost(
        ServiceProvider provider,
        RecordingHttpHandler handler,
        MovableClock clock,
        RecordingLogger<RaadtilboligMarketAssumptions> ratesLog)
    {
        _provider = provider;
        Handler = handler;
        Clock = clock;
        RatesLog = ratesLog;
    }

    /// <summary>Every request that reached the socket, token calls included.</summary>
    internal RecordingHttpHandler Handler { get; }

    /// <summary>Every request that reached the API rather than Cognito.</summary>
    internal IReadOnlyList<RecordedRequest> ApiCalls => [.. Handler.Requests.Where(request => !IsTokenCall(request))];

    /// <summary>The clock the token expiry is measured against.</summary>
    internal MovableClock Clock { get; }

    /// <summary>
    /// The address provider from a fresh scope: <c>BuildServiceProvider</c> leaves <c>ValidateScopes</c>
    /// off, so from the root a scoped token holder would be cached forever and pass every fetch count.
    /// </summary>
    internal IAddressProvider Provider => Resolve<IAddressProvider>();

    /// <summary>The token holder itself, through a fresh scope as <see cref="Provider"/> is.</summary>
    internal RaadtilboligAccessTokens Tokens => Resolve<RaadtilboligAccessTokens>();

    /// <summary>The transport itself, for what only its exception carries.</summary>
    internal RaadtilboligTransport Transport => Resolve<RaadtilboligTransport>();

    /// <summary>The live rates market, falling back to the default configured market.</summary>
    internal IMarketAssumptionsSource Rates => Resolve<IMarketAssumptionsSource>();

    /// <summary>The configured market the rates fall back to.</summary>
    internal ConfiguredMarketAssumptions Configured => Resolve<ConfiguredMarketAssumptions>();

    /// <summary>What the rates market logged.</summary>
    internal RecordingLogger<RaadtilboligMarketAssumptions> RatesLog { get; }

    /// <summary>
    /// A host over the real registration with zero retry delay: the tests count attempts, and the
    /// backoff between them is Polly's to prove.
    /// </summary>
    /// <param name="ratesTimeout">The budget for the rate quote; three seconds when not given.</param>
    /// <param name="lendingLimitPercent">The configured lending limit; the shipped 80 % when not given.</param>
    internal static RaadtilboligTestHost With(
        RecordingHttpHandler handler,
        RecordingLogger<RaadtilboligClient>? logger = null,
        Action<RaadtilboligOptions>? configure = null,
        TimeSpan? ratesTimeout = null,
        decimal? lendingLimitPercent = null)
    {
        var options = new RaadtilboligOptions
        {
            BaseAddress = BaseAddress,
            CognitoTokenUrl = new Uri(TokenUrl),
            CognitoClientId = ClientId,
            CognitoClientSecret = ClientSecret,
            RetryDelay = TimeSpan.Zero,
        };

        configure?.Invoke(options);

        var clock = new MovableClock(DateTimeOffset.UnixEpoch);
        var ratesLog = new RecordingLogger<RaadtilboligMarketAssumptions>();
        var services = new ServiceCollection().AddLogging();

        // Before AddPlatformRaadtilbolig, which registers the system clock with
        // TryAdd and would otherwise win.
        services.AddSingleton<TimeProvider>(clock);
        services.AddPlatformRaadtilbolig(options);
        services.AddPlatformRaadtilboligRates(
            ConfiguredAtFourPercent(lendingLimitPercent ?? TestMarkets.LendingLimitPercent),
            ratesTimeout ?? DefaultRatesTimeout);
        services.AddSingleton<ILogger<RaadtilboligMarketAssumptions>>(ratesLog);
        services.ConfigureHttpClientDefaults(builder =>
            builder.ConfigurePrimaryHttpMessageHandler(() => handler));

        if (logger is not null)
        {
            services.AddSingleton<ILogger<RaadtilboligClient>>(logger);
        }

        return new RaadtilboligTestHost(services.BuildServiceProvider(), handler, clock, ratesLog);
    }

    /// <summary>Whether a request went to the scripted Cognito rather than the API.</summary>
    internal static bool IsTokenCall(RecordedRequest request) => request.Uri.ToString() == TokenUrl;

    /// <summary>A handler that issues <see cref="IssuedToken"/> and leaves every API call to <paramref name="respond"/>.</summary>
    internal static RecordingHttpHandler IssuingThen(
        Func<RecordedRequest, CancellationToken, Task<HttpResponseMessage>> respond) =>
        new((request, token) => IsTokenCall(request)
            ? Task.FromResult(RecordingHttpHandler.Response(HttpStatusCode.OK, IssuedToken))
            : respond(request, token));

    /// <summary>A handler that issues <see cref="IssuedToken"/> and answers every API call the same way.</summary>
    internal static RecordingHttpHandler IssuingThen(HttpStatusCode status, string body) =>
        IssuingThen((_, _) => Task.FromResult(RecordingHttpHandler.Response(status, body)));

    /// <summary>Closes every scope <see cref="Resolve{T}"/> opened, then the container.</summary>
    public void Dispose()
    {
        foreach (var scope in _scopes)
        {
            scope.Dispose();
        }

        _provider.Dispose();
    }

    private static ConfiguredMarketAssumptions ConfiguredAtFourPercent(decimal lendingLimitPercent)
    {
        var market = new RefinancingMarketOptions
        {
            BenchmarkRatePercent = 4m,
            LendingLimitPercent = lendingLimitPercent,
        };

        return new ConfiguredMarketAssumptions(market);
    }

    /// <summary>
    /// Resolves through a new scope closed with the host: disposing it here would dispose a scoped
    /// <see cref="RaadtilboligAccessTokens"/> and fail on its semaphore rather than on the fetch count.
    /// </summary>
    private T Resolve<T>()
        where T : notnull
    {
        var scope = _provider.CreateScope();
        _scopes.Add(scope);

        return scope.ServiceProvider.GetRequiredService<T>();
    }
}
