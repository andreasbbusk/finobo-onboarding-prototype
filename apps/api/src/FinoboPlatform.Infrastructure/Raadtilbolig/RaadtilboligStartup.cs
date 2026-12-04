using System.Net;
using FinoboPlatform.Core.Modules.Address.Interfaces;
using FinoboPlatform.Core.Modules.Calculators.Refinancing.Interfaces;
using FinoboPlatform.Infrastructure.Calculators;
using FinoboPlatform.Infrastructure.Http;
using FinoboPlatform.Infrastructure.Raadtilbolig.Rates;
using FinoboPlatform.Infrastructure.Raadtilbolig.Seed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using Polly;
using Polly.Timeout;

namespace FinoboPlatform.Infrastructure.Raadtilbolig;

/// <summary>Registers the address-provider port, the rates market and the two HTTP clients behind them.</summary>
public static class RaadtilboligStartup
{
    private const string ApiPipelineName = "raadtilbolig";

    /// <summary>
    /// Wires <see cref="IAddressProvider"/>, its transport and the Cognito token singleton. Registered even
    /// unconfigured, so missing credentials fail each call as <c>not_configured</c>, instead of taking the API down.
    /// </summary>
    public static IServiceCollection AddPlatformRaadtilbolig(
        this IServiceCollection services,
        RaadtilboligOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);

        if (options.Seeded)
        {
            if (string.IsNullOrWhiteSpace(options.AddressCatalogPath))
            {
                SeededRaadtilboligHandler.LoadSeed();
            }
            else
            {
                if (!File.Exists(options.AddressCatalogPath))
                {
                    throw new FileNotFoundException("The configured DAR/BBR snapshot is missing.", options.AddressCatalogPath);
                }

                var path = options.AddressCatalogPath;
                services.AddSingleton(_ => new SnapshotAddressCatalog(path));
            }

            // Settings the seeded Cognito accepts, so the token holder runs as it does against the real one.
            options.CognitoTokenUrl = SeededRaadtilboligHandler.TokenUrl;
            options.CognitoClientId = "seeded";
            options.CognitoClientSecret = "seeded";
        }

        HttpRetryConfiguration.RequireRetryCountPollyAccepts(
            options.MaxRetryAttempts,
            $"{nameof(RaadtilboligOptions)}.{nameof(RaadtilboligOptions.MaxRetryAttempts)}");

        // TryAdd because a host that wired identity, the OTP module or persistence first
        // has already registered the same instance.
        services.TryAddSingleton(TimeProvider.System);

        // The onboarding calculation's facts lookup runs outside the request's token, so it takes its timeout from these.
        services.TryAddSingleton(options);

        // A singleton, and load-bearing: autocomplete fires per keystroke, and a scoped holder would fetch a
        // Cognito token per request and hit its rate limits.
        services.AddSingleton(provider => new RaadtilboligAccessTokens(
            provider.GetRequiredService<IHttpClientFactory>(),
            options,
            provider.GetRequiredService<TimeProvider>()));

        // The token call's deadline is its HttpClient.Timeout, which unlike a pipeline timeout spans buffering the body.
        var tokenClient = services.AddHttpClient(
            RaadtilboligAccessTokens.ClientName, client => client.Timeout = options.TokenTimeout);

        // The path carries the typed address or its slug, so neither the factory's loggers nor Sentry see it.
        // Its deadline is the transport's, which spans the token fetch, the call and its body.
        var apiClient = services.AddHttpClient(RaadtilboligTransport.ClientName, client =>
            {
                client.BaseAddress = HttpClientAddress.WithTrailingSlash(options.BaseAddress);
            })
            .KeepUrlsOutOfTelemetry();
        apiClient.AddResilienceHandler(ApiPipelineName, pipeline => Build(pipeline, options));

        if (options.Seeded)
        {
            // Under the resilience pipeline and the telemetry, at the socket, as the real network would be.
            tokenClient.ConfigurePrimaryHttpMessageHandler(() => new SeededRaadtilboligHandler());
            apiClient.ConfigurePrimaryHttpMessageHandler(provider =>
                new SeededRaadtilboligHandler(provider.GetService<SnapshotAddressCatalog>()));
        }

        // A singleton that takes a client per call, so the singleton rates source can hold it.
        services.AddSingleton<RaadtilboligTransport>();
        services.AddTransient<IAddressProvider, RaadtilboligClient>();

        return services;
    }

    /// <summary>Makes Raadtilbolig's live rates the refinancing market, falling back to <paramref name="configured"/>.</summary>
    /// <param name="timeout">How long the quote may take before the configured market applies.</param>
    public static IServiceCollection AddPlatformRaadtilboligRates(
        this IServiceCollection services,
        ConfiguredMarketAssumptions configured,
        TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configured);

        services.AddSingleton(configured);
        services.AddSingleton<IMarketAssumptionsSource>(provider => new RaadtilboligMarketAssumptions(
            provider.GetRequiredService<RaadtilboligTransport>(),
            configured,
            timeout,
            provider.GetRequiredService<ILogger<RaadtilboligMarketAssumptions>>()));

        return services;
    }

    // The total deadline is the transport's, over the token fetch and the call.
    // The attempt timeout ends at each attempt's headers, so a stalled body is not retried.
    private static void Build(ResiliencePipelineBuilder<HttpResponseMessage> pipeline, RaadtilboligOptions options)
    {
        pipeline
            .AddRetry(Retry(options))
            .AddTimeout(AttemptTimeout(options));
    }

    // A property lookup normally answers in about 5 s, so it gets the whole deadline as one attempt, and only a
    // fast failure before it is retried.
    private static TimeoutStrategyOptions AttemptTimeout(RaadtilboligOptions options)
    {
        var propertyLookups = new Uri(
            HttpClientAddress.WithTrailingSlash(options.BaseAddress), $"{RaadtilboligOptions.HousingPath}/");

        return new TimeoutStrategyOptions
        {
            TimeoutGenerator = arguments => ValueTask.FromResult(
                arguments.Context.GetRequestMessage()?.RequestUri is { } url && propertyLookups.IsBaseOf(url)
                    ? Timeout.InfiniteTimeSpan
                    : options.AttemptTimeout),
        };
    }

    private static HttpRetryStrategyOptions Retry(RaadtilboligOptions options)
    {
        var retry = new HttpRetryStrategyOptions
        {
            MaxRetryAttempts = options.MaxRetryAttempts,
            Delay = options.RetryDelay,
            BackoffType = DelayBackoffType.Exponential,
            UseJitter = true,

            // 429 is excluded from retry: honouring Retry-After would hold autocomplete open until the
            // total timeout instead of surfacing the rate limit.
            ShouldHandle = static arguments => ValueTask.FromResult(
                arguments.Outcome.Result?.StatusCode != HttpStatusCode.TooManyRequests
                && HttpClientResiliencePredicates.IsTransient(arguments.Outcome)),
        };

        // Unsafe methods are sent once, so the rates POST never doubles a call the provider may count against our
        // quota. The Cognito POST uses a separate named client.
        retry.DisableForUnsafeHttpMethods();

        return retry;
    }
}
