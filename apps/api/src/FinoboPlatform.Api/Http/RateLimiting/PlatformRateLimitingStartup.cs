using System.Globalization;
using System.Threading.RateLimiting;
using FinoboPlatform.Api.Errors;
using FinoboPlatform.Api.Http.TrustedProxy;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Errors;
using Microsoft.AspNetCore.RateLimiting;

namespace FinoboPlatform.Api.Http.RateLimiting;

/// <summary>
/// One limiter policy per entry in <see cref="RateLimits"/>, counted per IP before the guards and per
/// <see cref="RateLimitKey"/> after them. See <c>docs/api/shared/rate-limiting.md</c>.
/// </summary>
public static partial class PlatformRateLimitingStartup
{
    private const string RejectionMessage = "Too many requests. Please try again shortly.";

    /// <summary>Log category for the rejection line. A static class cannot be an <c>ILogger&lt;T&gt;</c>.</summary>
    private const string LogCategory = "FinoboPlatform.Api.Http.RateLimiter";

    /// <summary>Adds every policy. There is no global limit — an endpoint names the one it wants.</summary>
    public static void AddPlatformRateLimiting(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddRateLimiter(options => AddPolicies(options, PerIp));
    }

    /// <summary>Mounts the per-IP limiter. Must run after the forwarded-header middleware.</summary>
    public static void UsePlatformRateLimiting(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.UseRateLimiter();
    }

    /// <summary>Mounts the limiter for the account and proof keys. Must run after authorization.</summary>
    public static void UsePlatformAccountRateLimiting(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var options = new RateLimiterOptions();
        AddPolicies(options, PerGuardedKey);

        app.UseRateLimiter(options);
    }

    // Every name in both limiters, since each refuses an endpoint naming a policy it lacks.
    private static void AddPolicies(
        RateLimiterOptions options,
        Func<HttpContext, RateLimitPolicy, RateLimitPartition<RateLimitBucket>> partition)
    {
        options.OnRejected = RejectAsync;

        foreach (var policy in RateLimits.All)
        {
            options.AddPolicy(policy.Name, context => partition(context, policy));
        }
    }

    private static RateLimitPartition<RateLimitBucket> PerIp(HttpContext context, RateLimitPolicy policy) =>
        (policy.Key == RateLimitKey.ClientIp ? policy.PermitLimit : policy.IpPermitLimit) is int limit
            ? Partition(context, ClientKey(context, RateLimitKey.ClientIp), limit, policy.Window)
            : NoLimit;

    private static RateLimitPartition<RateLimitBucket> PerGuardedKey(HttpContext context, RateLimitPolicy policy) =>
        policy.Key == RateLimitKey.ClientIp
            ? NoLimit
            : Partition(context, ClientKey(context, policy.Key), policy.PermitLimit, policy.Window);

    private static RateLimitPartition<RateLimitBucket> NoLimit { get; } =
        RateLimitPartition.GetNoLimiter(default(RateLimitBucket));

    private static RateLimitPartition<RateLimitBucket> Partition(
        HttpContext context,
        string client,
        int limit,
        TimeSpan window) =>
        RateLimitPartition.GetFixedWindowLimiter(
            new RateLimitBucket(RouteKey(context.GetEndpoint()), client),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = limit,
                Window = window,

                // Reject rather than queue: a rate limit that made callers wait would
                // hold connections open, which is the opposite of what it is for.
                QueueLimit = 0,
            });

    /// <summary>The client half of the bucket key.</summary>
    /// <exception cref="UnauthorizedException">An account policy is on a route no session guard established a caller on.</exception>
    /// <exception cref="ForbiddenException">A proof policy is on a route no proof guard established a proof on.</exception>
    private static string ClientKey(HttpContext context, RateLimitKey key) => key switch
    {
        RateLimitKey.ClientIp => context.RequestServices.GetRequiredService<ClientIpResolver>().Resolve(context),
        RateLimitKey.Account => context.RequestServices.GetRequiredService<IAuthContext>().Caller.User.Id
            .ToString("D", CultureInfo.InvariantCulture),
        RateLimitKey.PhoneVerifiedProof => context.RequestServices.GetRequiredService<IPhoneVerifiedProofContext>()
            .Proof.Phone,
        _ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unmapped rate limit key."),
    };

    // The route template, not Endpoint.DisplayName, which WithDisplayName can rewrite, nor the path,
    // which would give every id in a templated route its own allowance.
    /// <summary>The endpoint half of the bucket key: the route template and its methods.</summary>
    private static string RouteKey(Endpoint? endpoint)
    {
        if (endpoint is not RouteEndpoint route)
        {
            return string.Empty;
        }

        var methods = route.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [];
        return $"{string.Join(',', methods)} {route.RoutePattern.RawText}";
    }

    /// <summary>
    /// Writes the 429 envelope directly, not via <see cref="TooManyRequestsException"/>:
    /// the exception middleware clears the response first and would drop <c>Retry-After</c>.
    /// </summary>
    private static ValueTask RejectAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        var http = context.HttpContext;

        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            http.Response.Headers.RetryAfter =
                ((int)retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
        }

        // The 4xx-trend signal. Never the partition key: an IP, an account id or a phone number,
        // all personal data.
        LogRateLimitExceeded(
            http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(LogCategory),
            http.TraceIdentifier,
            http.GetEndpoint()?.DisplayName ?? http.Request.Path.Value ?? string.Empty);

        return new ValueTask(ErrorEnvelope.WriteAsync(
            http,
            429,
            ApiErrorCode.TooManyRequests,
            RejectionMessage,
            cancellationToken: cancellationToken));
    }

    /// <summary>
    /// One bucket: a single endpoint's allowance for a single client. The route is in the
    /// key because two routes can share a policy, e.g. <c>confirmEmailChange</c>, and would otherwise halve each other.
    /// </summary>
    private readonly record struct RateLimitBucket(string Route, string Client);

    [LoggerMessage(
        EventId = 5,
        Level = LogLevel.Warning,
        Message = "rate limit exceeded {RequestId} {Route}")]
    private static partial void LogRateLimitExceeded(ILogger logger, string requestId, string route);
}
