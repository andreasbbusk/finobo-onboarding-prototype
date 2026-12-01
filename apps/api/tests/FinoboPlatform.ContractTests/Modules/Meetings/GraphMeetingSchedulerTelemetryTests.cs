using System.Net;
using System.Net.Http.Headers;
using System.Text;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Meetings;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;
using FinoboPlatform.Infrastructure.Meetings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Graph;
using Microsoft.Kiota.Abstractions.Authentication;
using Microsoft.Kiota.Http.HttpClientLibrary;
using Sentry.AspNetCore;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Meetings;

/// <summary>What a Graph refusal leaves in the answer, Sentry and the log, through the real request path.</summary>
// Builds a host, and building one replaces the Sentry SDK's process-global hub.
[Collection(PlatformHostSuite.Name)]
public sealed class GraphMeetingSchedulerTelemetryTests
{
    private const string TestDsn = "https://examplePublicKey@o0.ingest.sentry.io/0";

    private const string GroupId = "8f6c1e52-3a4b-4c7d-9e0f-112233445566";

    private const string ObjectId = "0b1c2d3e-0000-4000-8000-0000000000aa";

    private const string RefusalCode = "Request_ResourceNotFound";

    private const string Members =
        """{"value":[{"@odata.type":"#microsoft.graph.user","id":"0b1c2d3e-0000-4000-8000-000000000001","givenName":"Dennis","mail":"dennis@finobo.dk"}]}""";

    private const string Schedule = """{"value":[{"scheduleId":"dennis@finobo.dk","availabilityView":"0000000000000000"}]}""";

    private const string Created = """{"id":"AAMkAGI1AAAt9AHjAAA="}""";

    private static readonly string Refusal =
        $$$"""{"error":{"code":"{{{RefusalCode}}}","message":"The requested user '{{{ObjectId}}}' (Dennis Hansen, dennis@finobo.dk) is invalid."}}""";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_graph_refusal_ships_its_code_and_its_text()
    {
        var transport = new CapturingSentryTransport();
        var logs = new CapturingLoggerProvider();
        using var http = new HttpClient(new RefusingGraph(HttpStatusCode.NotFound, "/members"));
        await using var host = Start(http, transport, logs);

        // Next month always has times to offer, so Graph is always asked.
        using var response = await host.Client.GetAsync(new Uri("/meetings/slots?monthOffset=1", UriKind.Relative), Cancellation);

        await AssertShipsTheCodeAndTheTextAsync(host, response, transport, logs);
    }

    [Fact]
    public async Task A_refused_meeting_ships_its_code_and_its_text()
    {
        var transport = new CapturingSentryTransport();
        var logs = new CapturingLoggerProvider();
        using var http = new HttpClient(new RefusingGraph(HttpStatusCode.Forbidden, "/events"));
        await using var host = Start(http, transport, logs);

        using var response = await BookAsync(host);

        await AssertShipsTheCodeAndTheTextAsync(host, response, transport, logs);
    }

    // Next month's first slot is always offered, so the booking always reaches Graph.
    private static async Task<HttpResponseMessage> BookAsync(PlatformApiHost host)
    {
        var startsAt = MeetingHours.SlotsIn(TimeProvider.System.GetUtcNow(), monthOffset: 1)[0].StartsAt;
        var booking = $$"""
            {"firstName":"Åse","lastName":"Bjørnholm","email":"aase@finobo.dk","startsAt":"{{startsAt:O}}",
             "consents":[{"consentType":"marketing_information","granted":true}]}
            """;
        using var request = OnboardingApiHost.Proved(HttpMethod.Post, "/meetings/book", booking, ScriptedPhoneVerifiedProofReader.SignedToken);

        return await host.Client.SendAsync(request, Cancellation);
    }

    private static PlatformApiHost Start(HttpClient http, CapturingSentryTransport transport, CapturingLoggerProvider logs)
    {
        var graph = new GraphServiceClient(new HttpClientRequestAdapter(new AnonymousAuthenticationProvider(), httpClient: http));

        // Development validates scopes, as dev and the previews run, so a report resolved against the wrong scope fails here.
        return MeetingsApiHost.Start(environmentName: "Development", services: services =>
        {
            services.AddSingleton<ILoggerProvider>(logs);

            // The stub Program registered without the Graph keys gives way to the real registration over the scripted Graph.
            services.RemoveAll<IMeetingScheduler>();
            services.AddPlatformMeetingsGraph(GroupId, graph);
            CapturingOtlpHandler.CaptureExports(services).Configure<SentryAspNetCoreOptions>(options =>
            {
                options.Dsn = TestDsn;
                options.Transport = transport;
                options.AutoSessionTracking = false;
            });
        });
    }

    private static async Task AssertShipsTheCodeAndTheTextAsync(
        PlatformApiHost host,
        HttpResponseMessage response,
        CapturingSentryTransport transport,
        CapturingLoggerProvider logs)
    {
        await host.Services.GetRequiredService<IHub>().FlushAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.DoesNotContain("Hansen", await response.Content.ReadAsStringAsync(Cancellation), StringComparison.Ordinal);
        var shippedEvent = Assert.Single(transport.Envelopes("event"));
        Assert.Contains(RefusalCode, shippedEvent, StringComparison.Ordinal);
        Assert.Contains(logs.Records, record => record.Exception is BadGatewayException);
        Assert.Contains("Dennis Hansen", shippedEvent, StringComparison.Ordinal);
    }

    /// <summary>
    /// Answers the members, their free/busy with one consultant free all day and the meeting's creation, but every
    /// request to <paramref name="refusedPath"/> with Graph's <paramref name="refusal"/> for a user its text names,
    /// asking for an immediate resend.
    /// </summary>
    private sealed class RefusingGraph(HttpStatusCode refusal, string refusedPath) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            var (status, body) = path switch
            {
                _ when path.Contains(refusedPath, StringComparison.Ordinal) => (refusal, Refusal),
                _ when path.EndsWith("/members", StringComparison.Ordinal) => (HttpStatusCode.OK, Members),
                _ when path.EndsWith("/getSchedule", StringComparison.Ordinal) => (HttpStatusCode.OK, Schedule),
                _ => (HttpStatusCode.Created, Created),
            };

            // Graph's retry handler resends a clone of the answer's request, so without one it never resends.
            var response = new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
                RequestMessage = request,
            };
            response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.Zero);

            return Task.FromResult(response);
        }
    }
}
