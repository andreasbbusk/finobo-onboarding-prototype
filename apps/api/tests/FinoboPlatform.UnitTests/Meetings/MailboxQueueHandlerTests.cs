using System.Net;
using FinoboPlatform.Infrastructure.Meetings;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Hosts;
using Xunit;

namespace FinoboPlatform.UnitTests.Meetings;

/// <summary>The queue per mailbox, inside Graph's own middleware as production builds it, over a socket that holds requests.</summary>
public sealed class MailboxQueueHandlerTests
{
    private const string DennisEvents = "users/0b1c2d3e-0000-4000-8000-000000000001/events";

    private const string DennisSchedule = "users/0b1c2d3e-0000-4000-8000-000000000001/calendar/getSchedule";

    private const string GroupMembers = "groups/8f6c1e52-3a4b-4c7d-9e0f-112233445566/members";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    // Two paths into one mailbox, so a queue per path would let eight through.
    [Fact]
    public async Task Ten_requests_to_one_mailbox_put_at_most_four_on_the_wire_and_all_complete()
    {
        using var socket = new HoldingSocket();
        using var http = MeetingsGraphStartup.GraphHttp(socket);

        var sends = Enumerable.Range(0, 10).Select(index => SendAsync(http, index % 2 == 0 ? DennisEvents : DennisSchedule)).ToList();
        socket.Release();
        var statuses = await Task.WhenAll(sends);

        Assert.Equal(MailboxQueueHandler.Limit, socket.MostHeld);
        Assert.Equal(Enumerable.Repeat(HttpStatusCode.OK, 10), statuses);
    }

    [Fact]
    public async Task A_request_to_another_mailbox_does_not_wait_on_a_full_one()
    {
        const string LouiseEvents = "users/0b1c2d3e-0000-4000-8000-000000000002/events";
        using var socket = new HoldingSocket(request => request.RequestUri!.AbsolutePath.EndsWith(LouiseEvents, StringComparison.Ordinal)
            ? new HttpResponseMessage(HttpStatusCode.OK)
            : null);
        using var http = MeetingsGraphStartup.GraphHttp(socket);
        var fillers = Enumerable.Range(0, MailboxQueueHandler.Limit).Select(_ => SendAsync(http, DennisEvents)).ToList();

        Assert.Equal(HttpStatusCode.OK, await SendAsync(http, LouiseEvents).WaitAsync(TimeSpan.FromSeconds(10), Cancellation));

        socket.Release();
        await Task.WhenAll(fillers);
    }

    [Fact]
    public async Task Requests_to_no_mailbox_are_never_queued()
    {
        using var socket = new HoldingSocket();
        using var http = MeetingsGraphStartup.GraphHttp(socket);

        var sends = Enumerable.Range(0, MailboxQueueHandler.Limit + 1).Select(_ => SendAsync(http, GroupMembers)).ToList();
        socket.Release();
        await Task.WhenAll(sends);

        Assert.Equal(MailboxQueueHandler.Limit + 1, socket.MostHeld);
    }

    // The resend waits 30 seconds of real time unless cancelled, so the throttled request is cancelled once the slots are counted.
    [Fact]
    public async Task A_resend_waiting_out_retry_after_holds_no_slot()
    {
        using var socket = new HoldingSocket(request => request.RequestUri!.AbsolutePath.EndsWith(DennisSchedule, StringComparison.Ordinal)
            ? DirectoryStub.Throttled(HttpStatusCode.TooManyRequests, TimeSpan.FromSeconds(30))
            : null);
        using var http = MeetingsGraphStartup.GraphHttp(socket);
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        var throttled = http.GetAsync(new Uri(DennisSchedule, UriKind.Relative), waiting.Token);

        var held = Enumerable.Range(0, MailboxQueueHandler.Limit).Select(_ => SendAsync(http, DennisEvents)).ToList();

        Assert.Equal(MailboxQueueHandler.Limit, socket.MostHeld);
        await waiting.CancelAsync();
        socket.Release();
        await Task.WhenAll(held);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => throttled);
    }

    private static async Task<HttpStatusCode> SendAsync(HttpClient http, string path)
    {
        using var response = await http.GetAsync(new Uri(path, UriKind.Relative), Cancellation);

        return response.StatusCode;
    }
}
