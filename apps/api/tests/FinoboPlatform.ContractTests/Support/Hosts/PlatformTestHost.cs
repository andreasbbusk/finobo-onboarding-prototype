using System.Diagnostics;
using FinoboPlatform.Api;
using FinoboPlatform.Api.Errors;
using FinoboPlatform.Api.Http.RateLimiting;
using FinoboPlatform.Api.Http.TrustedProxy;
using FinoboPlatform.Api.Telemetry;
using FinoboPlatform.Api.Telemetry.Logging;
using FinoboPlatform.Api.Telemetry.Sentry;
using FinoboPlatform.ContractTests.Support.Probes;
using FinoboPlatform.Core.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>
/// The cross-cutting pipeline and a few probe endpoints, built from the wiring <c>Program.cs</c>
/// calls, because <c>WebApplicationFactory</c> configures too late to vary the trusted-proxy settings.
/// </summary>
internal sealed class PlatformTestHost : IAsyncDisposable
{
    /// <summary>
    /// Sets the connection address for a request, which <c>TestServer</c> leaves null.
    /// </summary>
    internal const string RemoteIpHeader = "x-test-remote-ip";

    /// <summary>Returns the IP the request would be rate-limited on.</summary>
    internal const string ClientIpProbe = "/__probe/client-ip";

    /// <summary>Returns the connection address as the pipeline sees it.</summary>
    internal const string ConnectionIpProbe = "/__probe/connection-ip";

    /// <summary>Throws, with the query's <c>email</c> in the message.</summary>
    internal const string ThrowingProbe = "/__probe/boom";

    /// <summary>Throws the <see cref="AppException"/> named by the <c>code</c> query.</summary>
    internal const string ErrorProbe = "/__probe/error";

    /// <summary>Throws a <c>bad_request</c> that carries details.</summary>
    internal const string DetailsProbe = "/__probe/error-details";

    /// <summary>Throws the request-validation failure, which maps to <c>bad_request</c>.</summary>
    internal const string RequestValidationProbe = "/__probe/request-validation";

    /// <summary>Binds a JSON body, so a malformed one raises a framework 4xx.</summary>
    internal const string BodyProbe = "/__probe/body";

    /// <summary>Throws a message full of characters the two serializers disagree about.</summary>
    internal const string AwkwardMessageProbe = "/__probe/awkward-message";

    /// <summary>Sets <c>Retry-After</c> and then throws, to show the header does not survive.</summary>
    internal const string HeaderProbe = "/__probe/header";

    /// <summary>GETs the query's <c>url</c>, so the request's span has a child.</summary>
    internal const string CallingProbe = "/__probe/call";

    /// <summary>
    /// Takes any one path segment. Writes the query's <c>text</c> to its span's <see cref="ProbeTextTag"/> and
    /// <see cref="ProbeTokenTag"/> attributes and to an event and a link on it, and a registered
    /// <see cref="SpanTagValue"/> to <see cref="ProbeValueTag"/>.
    /// </summary>
    internal const string TracedProbe = "/__probe/traced";

    /// <summary>The span attribute <see cref="TracedProbe"/> writes its <c>text</c> to.</summary>
    internal const string ProbeTextTag = "probe.text";

    /// <summary>A span attribute whose name the redaction rules treat as sensitive.</summary>
    internal const string ProbeTokenTag = "probe.token";

    /// <summary>The span attribute <see cref="TracedProbe"/> writes a registered <see cref="SpanTagValue"/> to.</summary>
    internal const string ProbeValueTag = "probe.value";

    /// <summary>A rate-limited probe per policy: this prefix plus the policy name.</summary>
    internal const string LimitedProbePrefix = "/__probe/limited/";

    /// <summary>One of two endpoints sharing <see cref="SharedPolicy"/>.</summary>
    internal const string SharedPolicyProbe = "/__probe/shared-policy/first";

    /// <summary>The other endpoint sharing <see cref="SharedPolicy"/>.</summary>
    internal const string SecondSharedPolicyProbe = "/__probe/shared-policy/second";

    /// <summary>
    /// The policy both shared-policy probes opt into — the tightest one, so
    /// exhausting it costs the fewest requests.
    /// </summary>
    internal static RateLimitPolicy SharedPolicy { get; } = RateLimits.ForgotPassword;

    private readonly WebApplication _app;

    private PlatformTestHost(WebApplication app)
    {
        _app = app;
        Client = app.GetTestClient();
    }

    /// <summary>A client bound to this host.</summary>
    internal HttpClient Client { get; }

    /// <summary>The host's container.</summary>
    internal IServiceProvider Services => _app.Services;

    /// <summary>Starts the host, optionally over settings of the test's choosing.</summary>
    internal static async Task<PlatformTestHost> StartAsync(
        IDictionary<string, string?>? settings = null,
        string environmentName = PlatformEnvironments.Test,
        Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = environmentName });

        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(settings ?? new Dictionary<string, string?>());

        builder.AddPlatformLogging();
        builder.AddPlatformSentry();
        builder.AddPlatformAnalytics();
        builder.AddPlatformTrustedProxy();
        builder.AddPlatformRateLimiting();
        builder.AddPlatformErrorHandling();
        configure?.Invoke(builder);

        var app = builder.Build();

        // Ahead of the forwarded headers, the way a real connection is.
        app.UseMiddleware<TestConnectionAddressMiddleware>();
        app.UsePlatformTrustedProxy();
        app.UsePlatformRequestLogging();
        app.UsePlatformErrorHandling();
        app.UsePlatformRateLimiting();
        MapProbes(app);
        app.MapPlatformNotFound();

        await app.StartAsync();
        return new PlatformTestHost(app);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }

    /// <summary>The body a probe answers a GET with.</summary>
    internal async Task<string> GetProbeAsync(string path, params (string Name, string Value)[] headers)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        foreach (var (name, value) in headers)
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }

        using var response = await Client.SendAsync(request, TestContext.Current.CancellationToken);
        return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }

    private static void MapProbes(WebApplication app)
    {
        app.MapGet(HealthRoute.Path, () => Results.Text("ok"));

        app.MapGet(ClientIpProbe, (HttpContext context, ClientIpResolver resolver) =>
            Results.Text(resolver.Resolve(context)));

        app.MapGet(ConnectionIpProbe, (HttpContext context) =>
            Results.Text(context.Connection.RemoteIpAddress?.ToString() ?? string.Empty));

        app.MapGet(TracedProbe + "/{segment}", (string? text, IServiceProvider services) =>
            TagSpan(text, services.GetService<SpanTagValue>()));

        app.MapGet(CallingProbe, async (string url) =>
        {
            using var client = new HttpClient();
            using var response = await client.GetAsync(new Uri(url));
            return Results.Text("ok");
        });

        MapErrorProbes(app);
        MapRateLimitProbes(app);
    }

    private static void MapErrorProbes(WebApplication app)
    {
        app.MapGet(ThrowingProbe, Throw);

        app.MapGet(ErrorProbe, IResult (string code) => throw ErrorProbes.ForCode(code));

        app.MapGet(DetailsProbe, IResult () =>
            throw new BadRequestException(ErrorProbes.ProbeMessage, ErrorProbes.Details));

        app.MapGet(RequestValidationProbe, IResult () =>
            throw BadRequestException.FromRequestValidation(ErrorProbes.Issues));

        app.MapGet(AwkwardMessageProbe, IResult () =>
            throw new BadRequestException(ErrorProbes.AwkwardMessage));

        app.MapGet(HeaderProbe, IResult (HttpContext context) =>
        {
            context.Response.Headers.RetryAfter = "42";
            throw new TooManyRequestsException();
        });

        app.MapPost(BodyProbe, (BodyProbePayload payload) => Results.Text(payload.Email));
    }

    /// <summary>
    /// One endpoint per policy, plus two on one policy, the shape <c>confirmEmailChange</c> has because both
    /// email-change confirm steps name it.
    /// </summary>
    private static void MapRateLimitProbes(WebApplication app)
    {
        foreach (var policy in RateLimits.All)
        {
            app.MapGet(LimitedProbePrefix + policy.Name, () => Results.Text("ok"))
                .RequireRateLimiting(policy.Name);
        }

        foreach (var path in new[] { SharedPolicyProbe, SecondSharedPolicyProbe })
        {
            app.MapGet(path, () => Results.Text("ok")).RequireRateLimiting(SharedPolicy.Name);
        }
    }

    private static IResult TagSpan(string? text, SpanTagValue? value)
    {
        var span = Activity.Current;
        var tags = new ActivityTagsCollection { [ProbeTextTag] = text };
        span?.SetTag(ProbeTextTag, text).SetTag(ProbeTokenTag, text).SetTag(ProbeValueTag, value);
        span?.AddEvent(new ActivityEvent(ProbeTextTag, tags: tags));
        span?.AddLink(new ActivityLink(span.Context, tags));
        return Results.Text("ok");
    }

    private static IResult Throw(string email) =>
        throw new InvalidOperationException($"signIn exploded for {email}");

    /// <summary>Body shape for <see cref="BodyProbe"/>.</summary>
    internal sealed record BodyProbePayload(string Email);
}
