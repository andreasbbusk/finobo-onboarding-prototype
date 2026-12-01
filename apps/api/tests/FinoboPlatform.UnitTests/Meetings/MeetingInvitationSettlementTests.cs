using System.Diagnostics;
using System.Net;
using System.Text.Json.Nodes;
using Azure.Messaging.ServiceBus;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.Infrastructure.Meetings;
using FinoboPlatform.Infrastructure.ServiceBus;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Hosts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Graph;
using Microsoft.Kiota.Abstractions.Authentication;
using Xunit;

namespace FinoboPlatform.UnitTests.Meetings;

/// <summary>The invitation's PATCH through the real Graph SDK over a stubbed socket, and how Graph's answer settles its message.</summary>
public sealed class MeetingInvitationSettlementTests : IAsyncDisposable
{
    private const string ConsultantId = "0b1c2d3e-0000-4000-8000-000000000002";

    private const string Email = "aase@example.dk";

    private const string BookingId = "5a0d9c3e-7b1f-4e2a-8c6d-9e0f1a2b3c4d";

    private const string ErrorCode = "ErrorInvalidRequest";

    private const int MaxDeliveryCount = 6;

    private static readonly BinaryData InvitationBody = BinaryData.FromString(
        $$"""{"bookingId":"{{BookingId}}","consultantId":"{{ConsultantId}}","calendarEventId":"{{DirectoryStub.CreatedEventId}}","email":"{{Email}}"}""");

    // Graph's text can quote the attendee, so a line or an issue that carried it would carry the email.
    private static readonly string RefusalBody = $$$"""{"error":{"code":"{{{ErrorCode}}}","message":"The attendee {{{Email}}} was refused"}}""";

    // Shorter than every backoff, so a wait on the real clock fails here rather than passing late.
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    private readonly RecordingIssueReporter _issues = new();

    private readonly RecordingLogger<MeetingInvitationSettlement> _logger = new();

    private readonly ManualClock _clock = new(DateTimeOffset.UnixEpoch);

    private readonly ServiceProvider _scopes;

    public MeetingInvitationSettlementTests() =>
        _scopes = new ServiceCollection().AddScoped<IIssueReporter>(_ => _issues).BuildServiceProvider();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _scopes.DisposeAsync();

    [Fact]
    public async Task A_2xx_completes_once_the_customer_is_a_required_attendee_of_the_consultants_event()
    {
        using var graph = DirectoryStub.Answering(HttpStatusCode.OK);
        var args = Delivery(InvitationBody);

        await Settlement(graph.Graph).SettleAsync(args);

        Assert.Equal("complete", args.Settlement);
        Assert.EndsWith($"/users/{ConsultantId}/events/{DirectoryStub.CreatedEventId}", Uri.UnescapeDataString(graph.LastUri!.AbsolutePath), StringComparison.Ordinal);
        var attendee = Assert.Single(JsonNode.Parse(graph.LastBody!)!["attendees"]!.AsArray())!;
        Assert.Equal<(string?, string?)>((Email, "required"), ((string?)attendee["emailAddress"]!["address"], (string?)attendee["type"]));
        Assert.Empty(_issues.Captured);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, 1, MeetingInvitationSettlement.EventNotFoundReason)]
    [InlineData(HttpStatusCode.BadRequest, 1, Redelivery.RejectedReason)]
    [InlineData(HttpStatusCode.InternalServerError, MaxDeliveryCount, Redelivery.RetriesExhaustedReason)]
    public async Task An_invitation_given_up_is_dead_lettered_at_once_with_one_issue_that_names_no_customer(
        HttpStatusCode status,
        int deliveryCount,
        string reason)
    {
        using var graph = DirectoryStub.Returning(status, "application/json", RefusalBody);
        var args = Delivery(InvitationBody, deliveryCount);

        await Settlement(graph.Graph).SettleAsync(args).WaitAsync(Guard, Cancellation);

        Assert.Equal(("dead-letter", reason), (args.Settlement, args.DeadLetterReason));
        Assert.Empty(_clock.Armed);
        AssertGaveUp(reason, (int)status, ErrorCode);
    }

    [Fact]
    public async Task An_unreadable_message_is_dead_lettered_at_once_without_calling_graph()
    {
        using var graph = DirectoryStub.Answering(HttpStatusCode.OK);
        var args = Delivery(BinaryData.FromString($$"""{"bookingId":"{{BookingId}}","consultantId":"{{ConsultantId}}"}"""));

        await Settlement(graph.Graph).SettleAsync(args);

        Assert.Equal(("dead-letter", MeetingInvitationSettlement.UnreadableReason), (args.Settlement, args.DeadLetterReason));
        Assert.Equal(0, graph.Calls);
        AssertGaveUp(MeetingInvitationSettlement.UnreadableReason, status: null, errorCode: null);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, 1)]
    [InlineData(HttpStatusCode.Forbidden, 3)]
    [InlineData(HttpStatusCode.TooManyRequests, MaxDeliveryCount - 1)]
    public async Task A_transient_failure_waits_out_its_backoff_under_the_lock_then_abandons(HttpStatusCode status, int deliveryCount)
    {
        using var graph = DirectoryStub.Returning(status, "application/json", RefusalBody);
        var args = Delivery(InvitationBody, deliveryCount);

        var settling = Settlement(graph.Graph).SettleAsync(args);
        await BackingOffAsync(settling);

        Assert.Null(args.Settlement);
        Assert.Equal([Redelivery.Backoff(deliveryCount)], _clock.Armed);
        _clock.Advance(Redelivery.Backoff(deliveryCount));
        await settling.WaitAsync(Guard, Cancellation);
        Assert.Equal("abandon", args.Settlement);
        var line = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.DoesNotContain(Email, line.Message, StringComparison.Ordinal);
        Assert.Empty(_issues.Captured);
    }

    // Through Graph's own middleware, whose retry handler throws its spent resends as one AggregateException.
    [Fact]
    public async Task A_429_left_after_graphs_resends_is_given_up_with_its_status()
    {
        using var graph = DirectoryStub.ReplyingThen(_ => Task.FromResult(DirectoryStub.Throttled(HttpStatusCode.TooManyRequests, TimeSpan.Zero)));
        using var http = MeetingsGraphStartup.GraphHttp(graph.Socket);
        var args = Delivery(InvitationBody, MaxDeliveryCount);

        await Settlement(new GraphServiceClient(http, new AnonymousAuthenticationProvider())).SettleAsync(args).WaitAsync(Guard, Cancellation);

        Assert.Equal(("dead-letter", Redelivery.RetriesExhaustedReason), (args.Settlement, args.DeadLetterReason));
        AssertGaveUp(Redelivery.RetriesExhaustedReason, (int)HttpStatusCode.TooManyRequests, errorCode: null);
    }

    [Fact]
    public async Task A_complete_that_fails_once_graph_took_the_invitation_neither_dead_letters_nor_raises_an_issue()
    {
        using var graph = DirectoryStub.Answering(HttpStatusCode.OK);
        var args = Delivery(InvitationBody, MaxDeliveryCount);
        args.SettlementFailure = new ServiceBusException("timed out", ServiceBusFailureReason.ServiceTimeout);

        await Assert.ThrowsAsync<ServiceBusException>(() => Settlement(graph.Graph).SettleAsync(args).WaitAsync(Guard, Cancellation));

        Assert.Null(args.DeadLetterReason);
        Assert.Empty(_issues.Captured);
    }

    [Fact]
    public async Task A_dead_letter_that_fails_raises_no_issue()
    {
        using var graph = DirectoryStub.Returning(HttpStatusCode.NotFound, "application/json", RefusalBody);
        var args = Delivery(InvitationBody);
        args.SettlementFailure = new ServiceBusException("lost", ServiceBusFailureReason.MessageLockLost);

        await Assert.ThrowsAsync<ServiceBusException>(() => Settlement(graph.Graph).SettleAsync(args));

        Assert.Empty(_issues.Captured);
    }

    [Theory]
    [InlineData("stop", false)]
    [InlineData("lock lost", false)]
    [InlineData("stop", true)]
    [InlineData("lock lost", true)]
    public async Task An_interruption_during_the_patch_or_the_backoff_leaves_the_message_unsettled_and_raises_nothing(
        string interruption,
        bool duringBackoff)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        using var graph = duringBackoff ? DirectoryStub.Returning(HttpStatusCode.InternalServerError, "application/json", RefusalBody) : DirectoryStub.Hanging();
        var args = Delivery(InvitationBody, cancellationToken: stop.Token);

        var settling = Settlement(graph.Graph).SettleAsync(args);
        await (duringBackoff ? BackingOffAsync(settling) : graph.Reached.WaitAsync(Guard, Cancellation));
        await (interruption == "stop" ? stop.CancelAsync() : args.LoseMessageLockAsync());
        await settling.WaitAsync(Guard, Cancellation);

        Assert.Null(args.Settlement);
        Assert.Equal(duringBackoff ? [LogLevel.Warning, LogLevel.Information] : [LogLevel.Information], _logger.Entries.Select(line => line.Level));
        Assert.Empty(_issues.Captured);
    }

    private static RecordingMessageArgs Delivery(BinaryData body, int deliveryCount = 1, CancellationToken? cancellationToken = null) =>
        new(
            ServiceBusModelFactory.ServiceBusReceivedMessage(body: body, messageId: BookingId, deliveryCount: deliveryCount),
            cancellationToken ?? Cancellation);

    private MeetingInvitationSettlement Settlement(GraphServiceClient graph) =>
        new(graph, MaxDeliveryCount, _scopes.GetRequiredService<IServiceScopeFactory>(), _clock, _logger);

    private void AssertGaveUp(string reason, int? status, string? errorCode)
    {
        var issue = Assert.Single(_issues.Captured);
        Assert.Equal(MeetingInvitationSettlement.GaveUpIssue, issue.Message);
        Assert.Equal(
            new Dictionary<string, object?> { ["reason"] = reason, ["bookingId"] = BookingId, ["status"] = status, ["errorCode"] = errorCode },
            issue.Context);
        var line = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Error, line.Level);
        Assert.Contains(BookingId, line.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Email, line.Message, StringComparison.Ordinal);
    }

    // The settlement runs on its own until it arms its backoff; only then may the clock be wound.
    private async Task BackingOffAsync(Task settling)
    {
        var stopwatch = Stopwatch.StartNew();

        while (!settling.IsCompleted && _clock.Armed.Count == 0 && stopwatch.Elapsed < Guard)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(5), Cancellation);
        }

        Assert.False(settling.IsCompleted);
    }
}
