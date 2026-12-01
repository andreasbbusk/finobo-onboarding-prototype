using System.Net;
using System.Net.Http.Headers;
using FinoboPlatform.Infrastructure.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using Polly;
using Polly.Timeout;

namespace FinoboPlatform.Infrastructure.HubSpot;

/// <summary>Registers <see cref="HubSpotTransport"/> over whichever pipeline the access token calls for.</summary>
public static class HubSpotStartup
{
    private const string PipelineName = "hubspot";

    private const string BearerScheme = "Bearer";

    /// <summary>
    /// Behind the portal guard and the retry with an access token; without one, over the stand-in
    /// <see cref="HubSpotOptions.LogWhenUnconfigured"/> selects, which never reaches the network.
    /// </summary>
    /// <returns>Whether the real transport was registered; false for the stand-in.</returns>
    public static bool AddPlatformHubSpot(this IServiceCollection services, HubSpotOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);

        HttpRetryConfiguration.RequireRetryCountPollyAccepts(
            options.MaxRetryAttempts,
            $"{nameof(HubSpotOptions)}.{nameof(HubSpotOptions.MaxRetryAttempts)}");

        services.AddSingleton(options);

        // The call deadline runs on it; TryAdd, as a module wired first may have registered it already.
        services.TryAddSingleton(TimeProvider.System);

        // Chosen once, and an absent token is never a throw: the build starts the host with no secrets.
        if (!options.HasAccessToken)
        {
            AddStandIn(services, options);

            return false;
        }

        AddHubSpot(services, options);

        return true;
    }

    private static IServiceCollection AddHubSpot(IServiceCollection services, HubSpotOptions options)
    {
        services.AddSingleton<HubSpotAccountPortal>();
        services.AddTransient<HubSpotPortalGuard>();

        // Read outside the lambda: AddHttpClient defers configuration to the first call.
        var credential = new AuthenticationHeaderValue(BearerScheme, options.AccessToken);

        // The guard is outermost, so its own account-info call goes through the retry and timeout below it.
        services.AddHttpClient<HubSpotTransport>(client =>
            {
                Configure(client, options);
                client.DefaultRequestHeaders.Authorization = credential;
            })
            .KeepUrlsOutOfTelemetry()
            .AddHttpMessageHandler<HubSpotPortalGuard>()
            .AddResilienceHandler(PipelineName, pipeline => Build(pipeline, options));

        return services;
    }

    private static IServiceCollection AddStandIn(IServiceCollection services, HubSpotOptions options)
    {
        services.AddHttpClient<HubSpotTransport>(client => Configure(client, options))
            .RemoveAllLoggers()
            .ConfigurePrimaryHttpMessageHandler(provider => options.LogWhenUnconfigured
                ? new LoggingHubSpotHandler(provider.GetRequiredService<ILogger<LoggingHubSpotHandler>>())
                : new NullHubSpotHandler());

        return services;
    }

    // HttpClient.Timeout is the total deadline, because only it spans buffering the body. Both pipelines drop
    // the factory's loggers, whose scope carries the path and with it a contact's email or id.
    private static void Configure(HttpClient client, HubSpotOptions options)
    {
        client.BaseAddress = HttpClientAddress.WithTrailingSlash(options.BaseAddress);
        client.Timeout = options.TotalTimeout;
        client.MaxResponseContentBufferSize = options.MaxResponseBytes;
    }

    private static void Build(ResiliencePipelineBuilder<HttpResponseMessage> pipeline, HubSpotOptions options)
    {
        pipeline
            .AddRetry(Retry(options))
            .AddTimeout(AttemptTimeout(options));
    }

    private static HttpRetryStrategyOptions Retry(HubSpotOptions options) => new()
    {
        MaxRetryAttempts = options.MaxRetryAttempts,
        Delay = options.RetryDelay,
        BackoffType = DelayBackoffType.Exponential,
        UseJitter = true,

        // Only a call that changes nothing is sent twice. 429 is answered rather than retried: HubSpot documents
        // no Retry-After and limits per ten-second window, so the caller decides when to try again.
        ShouldHandle = static arguments => ValueTask.FromResult(
            HubSpotMessageOptions.IsReplayable(arguments.Context.GetRequestMessage())
            && arguments.Outcome.Result?.StatusCode != HttpStatusCode.TooManyRequests
            && HttpClientResiliencePredicates.IsTransient(arguments.Outcome)),
    };

    // A call that is never retried gets the whole deadline rather than one attempt's share of it.
    private static TimeoutStrategyOptions AttemptTimeout(HubSpotOptions options) => new()
    {
        TimeoutGenerator = arguments => ValueTask.FromResult(
            HubSpotMessageOptions.IsReplayable(arguments.Context.GetRequestMessage())
                ? options.AttemptTimeout
                : Timeout.InfiniteTimeSpan),
    };
}
