using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Azure.Core;
using Azure.Identity;
using FinoboPlatform.Core;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Meetings;
using FinoboPlatform.Infrastructure.Meetings;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Hosts;
using Microsoft.Extensions.Logging;
using Microsoft.Graph;
using Microsoft.Kiota.Abstractions.Authentication;
using Xunit;

namespace FinoboPlatform.UnitTests.Meetings;

/// <summary>The consultant group's members, their free/busy and a booking, through the real Graph SDK over a stubbed socket.</summary>
public sealed class GraphMeetingSchedulerTests
{
    private const string GroupId = "8f6c1e52-3a4b-4c7d-9e0f-112233445566";

    private const string DennisId = "0b1c2d3e-0000-4000-8000-000000000001";

    private const string LouiseId = "0b1c2d3e-0000-4000-8000-000000000002";

    private const string MetteId = "0b1c2d3e-0000-4000-8000-000000000003";

    private const string MembersPath = $"/v1.0/groups/{GroupId}/members";

    private const string LouiseEvents = $"/users/{LouiseId}/events";

    private const string PhotoBytes = "a photo's bytes";

    private const string FailedCode = "ErrorMailRecipientNotFound";

    // Monday's opening hours, 08:00 to 20:00 Copenhagen time.
    private const int DayHalfHours = 24;

    // Monday's 10:00, the fifth half hour of its opening hours.
    private const int TenOClock = 4;

    // October's slots run from 06:00 UTC on the 1st to 19:00 UTC on the 31st.
    private const int WindowHalfHours = 1466;

    // Friday 23 October's 08:30, the first half hour past the notice at Now.
    private const int FridayAtHalfPastEight = 1057;

    // Friday 23 October 2026 at 08:00, two days before summer time ends.
    private static readonly DateTimeOffset Now = At("2026-10-23T08:00:00+02:00");

    private static readonly DateTimeOffset MondayAtTen = At("2026-10-26T10:00:00+01:00");

    private static readonly DateOnly October = new(2026, 10, 1);

    // Well under the deadlines, so only a deadline the injected clock drives answers in time.
    private static readonly TimeSpan AfterTheDeadline = TimeSpan.FromSeconds(1);

    // A Retry-After longer than every deadline, so only a deadline ends the wait.
    private static readonly TimeSpan PastEveryDeadline = TimeSpan.FromSeconds(30);

    private static readonly Guid AttemptId = Guid.Parse("5a0d9c3e-7b1f-4e2a-8c6d-9e0f1a2b3c4d");

    private static readonly MeetingAttendee Attendee = new("Åse", "Bjørnholm", "aase@example.dk", "+4522334455", HasMarketingConsent: true);

    private static readonly MeetingConsultant Louise = new(Guid.Parse(LouiseId), "Louise");

    private static readonly string[] Mailboxes = ["dennis@finobo.dk", "louise@finobo.dk", "mette@finobo.dk"];

    private static readonly MeetingReservationAnswer Refusal =
        MeetingReservationAnswer.Refused(MeetingBookingAttempt.NotBooked(MeetingBookingStatus.Blocked, new ConflictException()));

    private static readonly string Members = $$"""
        {"value":[
          {"@odata.type":"#microsoft.graph.user","id":"{{DennisId}}","givenName":"Dennis","surname":"Holm","mail":"dennis@finobo.dk"},
          {"@odata.type":"#microsoft.graph.user","id":"{{LouiseId}}","givenName":"Louise","mail":"louise@finobo.dk"},
          {"@odata.type":"#microsoft.graph.user","id":"{{MetteId}}","givenName":"Mette","mail":"mette@finobo.dk"},
          {"@odata.type":"#microsoft.graph.user","id":"0b1c2d3e-0000-4000-8000-000000000004","givenName":"Uden","mail":null}
        ]}
        """;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_consultants_are_the_groups_direct_members_with_a_mail()
    {
        using var graph = DirectoryStub.Replying(Members);

        var consultants = await SchedulerFor(graph).GetConsultantsAsync(Cancellation);

        Assert.Equal(["Dennis", "Louise", "Mette"], consultants.Select(consultant => consultant.FirstName));
        Assert.Equal(["Holm", null, null], consultants.Select(consultant => consultant.LastName));
        Assert.Equal(Mailboxes, consultants.Select(consultant => consultant.Email));
        Assert.Equal(Guid.Parse(DennisId), consultants[0].Id);
        Assert.EndsWith($"/groups/{GroupId}/members", graph.LastUri!.AbsolutePath, StringComparison.Ordinal);
        Assert.Contains("$select=id,givenName,surname,mail", Uri.UnescapeDataString(graph.LastUri.Query), StringComparison.Ordinal);
    }

    // Sunday's 08:00, the day summer time ends, is 97 half hours after Friday's 08:30, not the 95 the two wall clocks are apart.
    [Fact]
    public async Task A_consultants_free_half_hours_are_counted_in_half_hours_of_absolute_time()
    {
        using var graph = DirectoryStub.Replying(Members, Schedule(View(FridayAtHalfPastEight), View(FridayAtHalfPastEight + 97), View()));

        var freeTimes = await SchedulerFor(graph).GetFreeTimesAsync(October, Cancellation);

        Assert.Equal([At("2026-10-23T08:30:00+02:00")], freeTimes.Consultants[0].FreeStarts);
        Assert.Equal([At("2026-10-25T08:00:00+01:00")], freeTimes.Consultants[1].FreeStarts);
        Assert.Empty(freeTimes.Consultants[2].FreeStarts);
    }

    // availabilityView marks a tentative meeting 1, and it may still take place.
    [Fact]
    public async Task A_consultant_tentatively_booked_at_a_time_is_not_free_at_it()
    {
        var tentativeAtHalfPastEight = string.Concat(View().Select((busy, index) => index == FridayAtHalfPastEight ? '1' : busy));
        using var graph = DirectoryStub.Replying(Members, Schedule(View(FridayAtHalfPastEight + 1), tentativeAtHalfPastEight, View()));

        var freeTimes = await SchedulerFor(graph).GetFreeTimesAsync(October, Cancellation);

        Assert.Equal([At("2026-10-23T09:00:00+02:00")], freeTimes.Consultants.SelectMany(consultant => consultant.FreeStarts));
    }

    [Fact]
    public async Task A_group_with_no_member_with_a_mail_answers_502_with_only_the_member_count_on_its_cause()
    {
        var logger = new RecordingLogger<GraphMeetingScheduler>();
        using var graph = DirectoryStub.Replying(
            $$"""{"value":[{"@odata.type":"#microsoft.graph.user","id":"{{DennisId}}","givenName":"Dennis","mail":null}]}""");

        var failure = await Assert.ThrowsAsync<BadGatewayException>(() => SchedulerFor(graph, logger: logger).GetFreeTimesAsync(October, Cancellation));

        Assert.Equal(MeetingMessages.CalendarReadFailed, failure.Message);
        Assert.Equal(
            "The consultant group answered 1 members and none has a mail",
            Assert.IsType<GraphFailureException>(failure.InnerException).Message);

        // One line for one cause: whoever catches the 502 logs it, the request handler or the already booked lookup.
        Assert.Empty(logger.Entries);
    }

    [Fact]
    public async Task Free_busy_is_asked_through_a_consultants_mailbox_for_every_address_on_the_half_hour_grid()
    {
        using var graph = DirectoryStub.Replying(Members, Schedule(View(), View(), View()));

        await SchedulerFor(graph).GetFreeTimesAsync(October, Cancellation);

        using var body = JsonDocument.Parse(graph.LastBody!);
        var request = body.RootElement;
        Assert.EndsWith($"/users/{DennisId}/calendar/getSchedule", graph.LastUri!.AbsolutePath, StringComparison.Ordinal);
        Assert.Equal(Mailboxes, request.GetProperty("Schedules").EnumerateArray().Select(address => address.GetString()));
        Assert.Equal(30, request.GetProperty("AvailabilityViewInterval").GetInt32());
        Assert.Equal(("2026-10-01T06:00:00", "UTC"), DateTimeIn(request.GetProperty("StartTime")));
        Assert.Equal(("2026-10-31T19:00:00", "UTC"), DateTimeIn(request.GetProperty("EndTime")));
    }

    [Fact]
    public async Task A_consultant_answered_in_error_or_not_at_all_counts_as_busy_and_logs_their_id_the_reason_and_graphs_message()
    {
        var logger = new RecordingLogger<GraphMeetingScheduler>();
        using var graph = DirectoryStub.Replying(Members, $$"""{"value":[{{Entry("dennis@finobo.dk", View())}},{{Failed("mette@finobo.dk")}}]}""");

        var freeTimes = await SchedulerFor(graph, logger: logger).GetFreeTimesAsync(October, Cancellation);

        Assert.Empty(freeTimes.Consultants.SelectMany(consultant => consultant.FreeStarts));
        Assert.Equal([LogLevel.Warning, LogLevel.Warning], logger.Entries.Select(entry => entry.Level));
        Assert.Equal<(object?, object?)>(
            [(Guid.Parse(LouiseId), GraphMeetingScheduler.NoEntry), (Guid.Parse(MetteId), FailedCode)],
            logger.Entries.Select(entry => (entry.Fields["ConsultantId"], entry.Fields["Reason"])));
        Assert.Equal([null, FailedMessage("mette@finobo.dk")], logger.Entries.Select(entry => entry.Fields["GraphMessage"]));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(0)]
    public async Task A_free_busy_with_no_entry_answered_without_an_error_logs_each_member_and_answers_502_with_only_the_entry_count_on_its_cause(int entryCount)
    {
        var logger = new RecordingLogger<GraphMeetingScheduler>();
        using var graph = DirectoryStub.Replying(Members, $$"""{"value":[{{string.Join(",", Mailboxes.Take(entryCount).Select(Failed))}}]}""");

        var failure = await Assert.ThrowsAsync<BadGatewayException>(() => SchedulerFor(graph, logger: logger).GetFreeTimesAsync(October, Cancellation));

        Assert.Equal(MeetingMessages.CalendarReadFailed, failure.Message);
        Assert.Equal(
            $"The free/busy answered no consultant's calendar without an error, of {entryCount} entries",
            Assert.IsType<GraphFailureException>(failure.InnerException).Message);

        // Each member's warning comes before the 502, so Graph's message on every entry in error still shows.
        Assert.Equal<object?>(
            Mailboxes.Select((mailbox, index) => index < entryCount ? FailedMessage(mailbox) : null),
            logger.Entries.Select(entry => entry.Fields["GraphMessage"]));
    }

    [Fact]
    public async Task A_free_busy_answered_only_for_an_address_of_no_consultant_answers_502()
    {
        using var graph = DirectoryStub.Replying(Members, $$"""{"value":[{{Entry("someone@finobo.dk", View(0))}},{{Failed("mette@finobo.dk")}}]}""");

        var failure = await Assert.ThrowsAsync<BadGatewayException>(() => SchedulerFor(graph).GetFreeTimesAsync(October, Cancellation));

        Assert.Equal(
            "The free/busy answered no consultant's calendar without an error, of 2 entries",
            Assert.IsType<GraphFailureException>(failure.InnerException).Message);
    }

    [Fact]
    public async Task A_month_read_again_within_its_lifetime_is_answered_without_calling_graph()
    {
        var clock = new MovableClock(Now);
        using var socket = Elapsing(clock, Schedule(View(FridayAtHalfPastEight), View(), View()));
        using var http = MeetingsGraphStartup.GraphHttp(socket);
        var scheduler = ThroughGraphMiddleware(http, clock);

        var first = await scheduler.GetFreeTimesAsync(October, Cancellation);
        clock.Advance(GraphMeetingScheduler.FreeTimesLifetime - TimeSpan.FromSeconds(1));
        var second = await scheduler.GetFreeTimesAsync(October, Cancellation);

        Assert.Same(first, second);

        // Before the read, not after it or at the second request, since a booking settled meanwhile may not show.
        Assert.Equal(Now, second.ReadStartedAt);
        Assert.Equal(2, socket.Paths.Count);
    }

    [Fact]
    public async Task A_month_read_once_its_lifetime_is_up_calls_graph_again()
    {
        var clock = new MovableClock(Now);
        using var graph = DirectoryStub.Replying(Members, Schedule(View(), View(), View()), Members, Schedule(View(FridayAtHalfPastEight), View(), View()));
        var scheduler = SchedulerFor(graph, clock);

        await scheduler.GetFreeTimesAsync(October, Cancellation);
        clock.Advance(GraphMeetingScheduler.FreeTimesLifetime);
        var freeTimes = await scheduler.GetFreeTimesAsync(October, Cancellation);

        Assert.Equal([At("2026-10-23T08:30:00+02:00")], freeTimes.Consultants[0].FreeStarts);
        Assert.Equal(4, graph.Calls);
    }

    [Fact]
    public async Task A_month_read_with_a_calendar_missing_or_in_error_is_kept_and_answers_who_was_unanswered_and_why()
    {
        using var graph = DirectoryStub.Replying(Members, $$"""{"value":[{{Entry("dennis@finobo.dk", View(FridayAtHalfPastEight))}},{{Failed("mette@finobo.dk")}}]}""");
        var scheduler = SchedulerFor(graph);

        var (freeTimes, unanswered) = await scheduler.ReadFreeTimesAsync(October, Cancellation);

        Assert.Same(freeTimes, await scheduler.GetFreeTimesAsync(October, Cancellation));
        Assert.Equal(2, graph.Calls);
        Assert.Equal(
            [
                new UnansweredCalendar(Guid.Parse(LouiseId), GraphMeetingScheduler.NoEntry, null),
                new UnansweredCalendar(Guid.Parse(MetteId), FailedCode, FailedMessage("mette@finobo.dk")),
            ],
            unanswered);
    }

    [Fact]
    public async Task Each_month_is_read_and_kept_on_its_own()
    {
        using var graph = DirectoryStub.Replying(
            Members, Schedule(View(FridayAtHalfPastEight), View(), View()), Members, Schedule(View(), View(), View()));
        var scheduler = SchedulerFor(graph);

        var october = await scheduler.GetFreeTimesAsync(October, Cancellation);
        var november = await scheduler.GetFreeTimesAsync(October.AddMonths(1), Cancellation);

        Assert.Equal([At("2026-10-23T08:30:00+02:00")], october.Consultants[0].FreeStarts);
        Assert.Empty(november.Consultants.SelectMany(consultant => consultant.FreeStarts));
        Assert.Same(october, await scheduler.GetFreeTimesAsync(October, Cancellation));
        Assert.Equal(4, graph.Calls);
    }

    [Fact]
    public async Task A_failed_month_read_is_not_kept_so_the_next_read_calls_graph_again()
    {
        using var graph = DirectoryStub.Replying(Members, """{"value":[]}""", Members, Schedule(View(FridayAtHalfPastEight), View(), View()));
        var scheduler = SchedulerFor(graph);

        await Assert.ThrowsAsync<BadGatewayException>(() => scheduler.GetFreeTimesAsync(October, Cancellation));
        var freeTimes = await scheduler.GetFreeTimesAsync(October, Cancellation);

        Assert.Equal([At("2026-10-23T08:30:00+02:00")], freeTimes.Consultants[0].FreeStarts);
        Assert.Equal(4, graph.Calls);
    }

    [Fact]
    public async Task Closed_days_still_apply_to_a_month_read_from_memory()
    {
        var clock = new FixedClock(Now);
        var closedDayRepository = new ScriptedMeetingClosedDayRepository();
        using var graph = DirectoryStub.Replying(Members, Schedule(View(FridayAtHalfPastEight), View(FridayAtHalfPastEight + 145), View()));
        var service = new MeetingSlotsService(
            SchedulerFor(graph, clock),
            closedDayRepository,
            new ScriptedMeetingBookingRepository(),
            ScriptedFinoboConsultantRepository.Bookable(Guid.Parse(DennisId), Guid.Parse(LouiseId)),
            clock);

        await service.GetSlotsAsync(0, Cancellation);
        closedDayRepository.ClosedDays.Add(new DateOnly(2026, 10, 23));
        var slots = await service.GetSlotsAsync(0, Cancellation);

        Assert.Equal([At("2026-10-26T08:00:00+01:00")], slots.Select(slot => slot.StartsAt));
        Assert.Equal(2, graph.Calls);
    }

    // The kept month has Louise alone free at Monday's ten; by the booking she is busy there, as after a meeting put in Outlook.
    [Fact]
    public async Task A_recheck_reads_graph_even_while_its_month_is_kept()
    {
        var clock = new MovableClock(Now);
        using var graph = DirectoryStub.Replying(
            Members, Schedule(View(), View(FridayAtHalfPastEight + 145 + TenOClock), View()), Members, Schedule(DayView(), DayView(), DayView()));
        var scheduler = SchedulerFor(graph, clock);

        var month = await scheduler.GetFreeTimesAsync(October, Cancellation);
        clock.Advance(GraphMeetingScheduler.FreeTimesLifetime - TimeSpan.FromSeconds(1));
        var candidates = await CandidatesAsync(scheduler);

        Assert.Equal([MondayAtTen], month.Consultants[1].FreeStarts);
        Assert.Empty(candidates);
        Assert.Same(month, await scheduler.GetFreeTimesAsync(October, Cancellation));
        Assert.Equal(4, graph.Calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task A_refusing_or_failing_graph_answers_502(HttpStatusCode status)
    {
        using var graph = DirectoryStub.Answering(status);

        var failure = await Assert.ThrowsAsync<BadGatewayException>(() => SchedulerFor(graph).GetFreeTimesAsync(October, Cancellation));

        Assert.Equal(MeetingMessages.CalendarReadFailed, failure.Message);
        Assert.Equal(
            $"Graph failed with status {(int)status} and code {DirectoryStub.RefusalCode}, saying \"{DirectoryStub.RefusalMessage}\"",
            Assert.IsType<GraphFailureException>(failure.InnerException).Message);
    }

    // A mailbox outside the Exchange scope answers 403, and a member with a mail but no mailbox 404.
    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task Free_busy_refused_through_a_consultants_mailbox_is_asked_through_the_next_ones_and_counts_that_consultant_as_busy(HttpStatusCode refusal)
    {
        var logger = new RecordingLogger<GraphMeetingScheduler>();
        var sends = 0;
        using var graph = DirectoryStub.ReplyingThen(
            _ => Task.FromResult(sends++ == 0
                ? DirectoryStub.Response(refusal)
                : Json(Schedule(View(FridayAtHalfPastEight), View(FridayAtHalfPastEight + 1), View()))),
            Members);

        var freeTimes = await SchedulerFor(graph, logger: logger).GetFreeTimesAsync(October, Cancellation);

        Assert.Equal(["Louise", "Mette"], freeTimes.Consultants.Select(calendar => calendar.Consultant.FirstName));
        Assert.Equal([At("2026-10-23T09:00:00+02:00")], freeTimes.Consultants.SelectMany(calendar => calendar.FreeStarts));
        Assert.Equal((3, ScheduleThrough(LouiseId)), (graph.Calls, graph.LastUri!.AbsolutePath));
        using var body = JsonDocument.Parse(graph.LastBody!);
        Assert.Equal(3, body.RootElement.GetProperty("Schedules").GetArrayLength());

        // The refusal's own line, then Dennis's unanswered calendar's line.
        Assert.Equal([LogLevel.Warning, LogLevel.Warning], logger.Entries.Select(entry => entry.Level));
        Assert.Equal(
            ((object?)(int)refusal, (object?)DirectoryStub.RefusalMessage, (object?)Guid.Parse(DennisId), (object?)GraphMeetingScheduler.MailboxRefused),
            (logger.Entries[0].Fields["StatusCode"], logger.Entries[0].Fields["GraphMessage"], logger.Entries[1].Fields["ConsultantId"], logger.Entries[1].Fields["Reason"]));
    }

    // A refusal with no body throws the SDK's own text instead of an OData error, and that text stays out of the warning.
    [Fact]
    public async Task A_mailbox_refusal_without_graphs_error_logs_no_graph_message()
    {
        var logger = new RecordingLogger<GraphMeetingScheduler>();
        var sends = 0;
        using var graph = DirectoryStub.ReplyingThen(
            _ => Task.FromResult(sends++ == 0 ? new HttpResponseMessage(HttpStatusCode.Forbidden) : Json(Schedule(View(), View(), View()))),
            Members);

        await SchedulerFor(graph, logger: logger).GetFreeTimesAsync(October, Cancellation);

        Assert.Null(logger.Entries[0].Fields["GraphMessage"]);
    }

    // The scope that refuses a call through a mailbox refuses a meeting in it, so Dennis, shown free all day, is never booked.
    [Fact]
    public async Task A_consultant_whose_mailbox_refused_free_busy_is_not_booked()
    {
        using var socket = new HoldingSocket(request => request.RequestUri!.AbsolutePath switch
        {
            MembersPath => Json(Members),
            var path when path == ScheduleThrough(DennisId) => DirectoryStub.Response(HttpStatusCode.Forbidden),
            var path when path.EndsWith("/getSchedule", StringComparison.Ordinal) =>
                Json(Schedule(DayView([.. Enumerable.Range(0, DayHalfHours)]), DayView(TenOClock), DayView())),
            _ => DirectoryStub.Response(HttpStatusCode.Created),
        });
        using var http = MeetingsGraphStartup.GraphHttp(socket);

        var attempt = await ThroughGraphMiddleware(http).BookAsync(
            AttemptId, Attendee, MondayAtTen, (_, candidates, _) => Task.FromResult(MeetingReservationAnswer.Reserved(candidates[0])), Cancellation);

        Assert.Equal((MeetingBookingStatus.Booked, Louise.Id), (attempt.Status, attempt.Booking?.Consultant?.Id));
        Assert.Equal([MembersPath, ScheduleThrough(DennisId), ScheduleThrough(LouiseId), $"/v1.0{LouiseEvents}"], socket.Paths);
    }

    // A gateway's HTML 403 fails to parse before the SDK sees its status, so it is not a mailbox's refusal.
    [Fact]
    public async Task Free_busy_answered_with_a_body_the_sdk_cannot_parse_through_a_consultants_mailbox_answers_502_without_the_next_one()
    {
        using var socket = new HoldingSocket(request => request.RequestUri!.AbsolutePath == MembersPath
            ? Json(Members)
            : new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("<html>403 Forbidden</html>", Encoding.UTF8, "text/html") });
        using var http = MeetingsGraphStartup.GraphHttp(socket);

        var failure = await Assert.ThrowsAsync<BadGatewayException>(() => ThroughGraphMiddleware(http).GetFreeTimesAsync(October, Cancellation));

        Assert.StartsWith(
            "Graph answered a body the SDK could not parse",
            Assert.IsType<GraphFailureException>(failure.InnerException).Message,
            StringComparison.Ordinal);
        Assert.Equal([MembersPath, ScheduleThrough(DennisId)], socket.Paths);
    }

    [Fact]
    public async Task A_failover_still_running_at_the_reads_deadline_answers_502_without_the_next_one()
    {
        var clock = new ManualClock(Now);
        using var socket = RefusedThroughDennisThenHeld();
        using var http = MeetingsGraphStartup.GraphHttp(socket);

        var reading = ThroughGraphMiddleware(http, clock).GetFreeTimesAsync(October, Cancellation);
        await UntilAsync(() => socket.Paths.Contains(ScheduleThrough(LouiseId)));
        clock.Advance(Timeouts.GraphMeetingRead);
        var failure = await Assert.ThrowsAsync<BadGatewayException>(() => reading.WaitAsync(AfterTheDeadline, Cancellation));

        Assert.Equal("The call to Graph did not finish; Graph answered 200, 403", Assert.IsType<GraphFailureException>(failure.InnerException).Message);
        Assert.Equal([MembersPath, ScheduleThrough(DennisId), ScheduleThrough(LouiseId)], socket.Paths);
    }

    [Fact]
    public async Task A_caller_who_leaves_during_a_failover_gets_a_cancellation_without_the_next_one()
    {
        using var socket = RefusedThroughDennisThenHeld();
        using var http = MeetingsGraphStartup.GraphHttp(socket);
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);

        var reading = ThroughGraphMiddleware(http, new ManualClock(Now)).GetFreeTimesAsync(October, caller.Token);
        await UntilAsync(() => socket.Paths.Contains(ScheduleThrough(LouiseId)));
        await caller.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reading.WaitAsync(TimeSpan.FromSeconds(10), Cancellation));
        Assert.Equal([MembersPath, ScheduleThrough(DennisId), ScheduleThrough(LouiseId)], socket.Paths);
    }

    [Fact]
    public async Task Free_busy_refused_through_every_consultants_mailbox_answers_502_with_every_status()
    {
        using var socket = FreeBusyFailing(HttpStatusCode.Forbidden);
        using var http = MeetingsGraphStartup.GraphHttp(socket);

        var failure = await Assert.ThrowsAsync<BadGatewayException>(() => ThroughGraphMiddleware(http).GetFreeTimesAsync(October, Cancellation));

        Assert.Equal(MeetingMessages.CalendarReadFailed, failure.Message);
        Assert.Equal(
            $"Graph failed with status 403 and code {DirectoryStub.RefusalCode}, saying \"{DirectoryStub.RefusalMessage}\"; Graph answered 200, 403, 403, 403",
            Assert.IsType<GraphFailureException>(failure.InnerException).Message);
        Assert.Equal([MembersPath, ScheduleThrough(DennisId), ScheduleThrough(LouiseId), ScheduleThrough(MetteId)], socket.Paths);
    }

    // A 429 is resent three times, a 500 not at all, and neither through the next mailbox.
    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, 4, "Graph failed with status 429 and code ; Graph answered 200, 429, 429, 429, 429")]
    [InlineData(HttpStatusCode.InternalServerError, 1, $"Graph failed with status 500 and code {DirectoryStub.RefusalCode}, saying \"{DirectoryStub.RefusalMessage}\"; Graph answered 200, 500")]
    public async Task Free_busy_failing_through_a_consultants_mailbox_otherwise_answers_502_without_the_next_one(HttpStatusCode status, int sends, string cause)
    {
        using var socket = FreeBusyFailing(status);
        using var http = MeetingsGraphStartup.GraphHttp(socket);

        var failure = await Assert.ThrowsAsync<BadGatewayException>(() => ThroughGraphMiddleware(http).GetFreeTimesAsync(October, Cancellation));

        Assert.Equal(cause, Assert.IsType<GraphFailureException>(failure.InnerException).Message);
        Assert.Equal([MembersPath, .. Enumerable.Repeat(ScheduleThrough(DennisId), sends)], socket.Paths);
    }

    // The members' 200 comes first: a read's calls share one list of Graph's answers.
    [Fact]
    public async Task A_read_whose_resends_are_spent_answers_502_with_every_status_and_without_graphs_text()
    {
        var sends = 0;
        using var graph = DirectoryStub.ReplyingThen(
            _ => Throttled(sends++ == 0 ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.TooManyRequests), Members);
        using var http = GraphClientFactory.Create(finalHandler: graph.Socket);

        var failure = await Assert.ThrowsAsync<BadGatewayException>(() => ThroughGraphMiddleware(http).GetFreeTimesAsync(October, Cancellation));

        Assert.Equal(4, sends);
        Assert.Equal(
            "Graph failed with status 429 and code ; Graph answered 200, 503, 429, 429, 429",
            Assert.IsType<GraphFailureException>(failure.InnerException).Message);
        Assert.DoesNotContain(DirectoryStub.RefusalMessage, failure.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_read_whose_wait_for_a_resend_outlasts_the_deadline_answers_502_with_the_statuses_graph_answered()
    {
        var clock = new ManualClock(Now);
        var sent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var graph = DirectoryStub.ReplyingThen(
            _ =>
            {
                sent.TrySetResult();
                return Task.FromResult(DirectoryStub.Throttled(HttpStatusCode.TooManyRequests, PastEveryDeadline));
            },
            Members);
        using var http = GraphClientFactory.Create(finalHandler: graph.Socket);

        var reading = ThroughGraphMiddleware(http, clock).GetFreeTimesAsync(October, Cancellation);
        await sent.Task.WaitAsync(TimeSpan.FromSeconds(10), Cancellation);
        clock.Advance(Timeouts.GraphMeetingRead);
        var failure = await Assert.ThrowsAsync<BadGatewayException>(() => reading.WaitAsync(AfterTheDeadline, Cancellation));

        var cause = Assert.IsType<GraphFailureException>(failure.InnerException);
        Assert.Equal("The call to Graph did not finish; Graph answered 200, 429", cause.Message);
        Assert.IsType<TaskCanceledException>(cause.InnerException);
    }

    // A gateway in front of Graph can answer a page of its own; the body can name anything, so none of it is kept.
    [Theory]
    [InlineData("text/html", "<html><body>504 Gateway Time-out for dennis@finobo.dk</body></html>")]
    [InlineData("text/plain", "upstream timed out for dennis@finobo.dk")]
    [InlineData("application/json", """{"error": dennis@finobo.dk""")]
    public async Task A_body_graphs_sdk_cannot_parse_answers_502_without_its_text(string mediaType, string body)
    {
        using var graph = DirectoryStub.Returning(HttpStatusCode.GatewayTimeout, mediaType, body);

        var failure = await Assert.ThrowsAsync<BadGatewayException>(() => SchedulerFor(graph).GetFreeTimesAsync(October, Cancellation));

        Assert.Equal(MeetingMessages.CalendarReadFailed, failure.Message);
        Assert.Null(Assert.IsType<GraphFailureException>(failure.InnerException).InnerException);
        Assert.DoesNotContain("dennis", failure.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_credential_that_cannot_get_a_token_answers_502()
    {
        var clock = new FixedClock(Now);
        using var graph = new GraphServiceClient(new RefusingCredential());
        var scheduler = new GraphMeetingScheduler(graph, GroupId, Random.Shared, clock, new RecordingLogger<GraphMeetingScheduler>());

        var failure = await Assert.ThrowsAsync<BadGatewayException>(() => scheduler.GetConsultantsAsync(Cancellation));

        Assert.IsType<CredentialUnavailableException>(failure.InnerException);
    }

    [Fact]
    public async Task A_caller_who_cancels_gets_a_cancellation_not_a_502()
    {
        using var graph = DirectoryStub.Hanging();
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);

        var reading = SchedulerFor(graph, new ManualClock(Now)).GetConsultantsAsync(caller.Token);
        await graph.Reached.WaitAsync(TimeSpan.FromSeconds(10), Cancellation);
        await caller.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reading.WaitAsync(TimeSpan.FromSeconds(10), Cancellation));
    }

    // The booking's two reads stop sooner, so its Graph calls fit inside the web's wait; the slots' and the consultant sync's keep theirs.
    [Theory]
    [InlineData("recheck", true)]
    [InlineData("own meeting", true)]
    [InlineData("free times", false)]
    [InlineData("consultants", false)]
    [InlineData("photo", false)]
    public async Task A_read_still_running_at_its_deadline_answers_502(string read, bool forBooking)
    {
        var clock = new ManualClock(Now);
        using var graph = DirectoryStub.Hanging();
        var scheduler = SchedulerFor(graph, clock);
        var deadline = forBooking ? Timeouts.GraphMeetingBookingRead : Timeouts.GraphMeetingRead;

        Task reading = read switch
        {
            "recheck" => BookAsync(scheduler),
            "own meeting" => scheduler.FindMeetingStartAsync(Louise.Id, DirectoryStub.CreatedEventId, Cancellation),
            "free times" => scheduler.GetFreeTimesAsync(October, Cancellation),
            "consultants" => scheduler.GetConsultantsAsync(Cancellation),
            _ => scheduler.GetPhotoAsync(Louise.Id, Cancellation),
        };
        await graph.Reached.WaitAsync(TimeSpan.FromSeconds(10), Cancellation);
        Assert.Equal([deadline], clock.Armed);
        clock.Advance(deadline);

        var failure = await Assert.ThrowsAsync<BadGatewayException>(() => reading.WaitAsync(AfterTheDeadline, Cancellation));
        Assert.Equal(read == "photo" ? GraphMeetingScheduler.PhotoReadFailed : MeetingMessages.CalendarReadFailed, failure.Message);
    }

    // The draws would put Dennis first, so only the free half hours can put Louise there.
    [Fact]
    public async Task The_candidates_are_the_consultants_free_at_the_slot_with_the_most_free_half_hours_that_day_first()
    {
        using var graph = DirectoryStub.Replying(Members, Schedule(DayView(4, 5), DayView(0, 1, 2, 3, 4), DayView(0, 1, 2, 3, 5, 6, 7, 8)));

        var candidates = await CandidatesAsync(SchedulerFor(graph, random: new ScriptedRandom(0, 1)));

        Assert.Equal(["Louise", "Dennis"], candidates.Select(consultant => consultant.FirstName));
    }

    [Theory]
    [InlineData(0, 1, "Dennis")]
    [InlineData(1, 0, "Louise")]
    public async Task Consultants_with_as_many_free_half_hours_are_offered_in_random_order(int dennisDraw, int louiseDraw, string first)
    {
        using var graph = DirectoryStub.Replying(Members, Schedule(DayView(3, 4), DayView(4, 5), DayView()));

        var candidates = await CandidatesAsync(SchedulerFor(graph, random: new ScriptedRandom(dennisDraw, louiseDraw)));

        Assert.Equal(first, candidates[0].FirstName);
        Assert.Equal(2, candidates.Count);
    }

    [Fact]
    public async Task The_recheck_asks_every_consultants_free_busy_over_the_requested_days_opening_hours()
    {
        using var graph = DirectoryStub.Replying(Members, Schedule(DayView(), DayView(), DayView()));

        Assert.Empty(await CandidatesAsync(SchedulerFor(graph)));

        using var body = JsonDocument.Parse(graph.LastBody!);
        var request = body.RootElement;
        Assert.Equal(3, request.GetProperty("Schedules").GetArrayLength());
        Assert.Equal(("2026-10-26T07:00:00", "UTC"), DateTimeIn(request.GetProperty("StartTime")));
        Assert.Equal(("2026-10-26T19:00:00", "UTC"), DateTimeIn(request.GetProperty("EndTime")));
    }

    [Fact]
    public async Task A_recheck_with_no_consultants_calendar_answered_answers_502_without_reserving()
    {
        using var graph = DirectoryStub.Replying(
            Members, $$"""{"value":[{{Failed("dennis@finobo.dk")}},{{Failed("louise@finobo.dk")}},{{Failed("mette@finobo.dk")}}]}""");
        var reserved = false;

        var failure = await Assert.ThrowsAsync<BadGatewayException>(() => SchedulerFor(graph).BookAsync(
            AttemptId,
            Attendee,
            MondayAtTen,
            (_, _, _) =>
            {
                reserved = true;
                return Task.FromResult(Refusal);
            },
            Cancellation));

        Assert.False(reserved);
        Assert.Equal(MeetingMessages.CalendarReadFailed, failure.Message);
        Assert.IsType<GraphFailureException>(failure.InnerException);
    }

    // Off the grid, past the last start, inside the notice, and past the horizon.
    [Theory]
    [InlineData("2026-10-26T10:15:00+01:00")]
    [InlineData("2026-10-26T20:00:00+01:00")]
    [InlineData("2026-10-23T08:00:00+02:00")]
    [InlineData("2026-12-28T10:00:00+01:00")]
    public async Task A_start_the_free_times_would_not_offer_has_no_candidates_and_reads_no_calendar(string startsAt)
    {
        using var graph = DirectoryStub.Replying(Members, Schedule(DayView(TenOClock), DayView(), DayView()));

        Assert.Empty(await CandidatesAsync(SchedulerFor(graph), At(startsAt)));
        Assert.Equal(0, graph.Calls);
    }

    [Fact]
    public async Task The_meeting_is_created_at_exactly_the_reserved_slot_under_the_attempts_id_without_attendees()
    {
        using var graph = Booking(_ => Task.FromResult(DirectoryStub.Response(HttpStatusCode.Created)));

        var attempt = await BookAsync(SchedulerFor(graph));

        Assert.Equal((MeetingBookingStatus.Booked, DirectoryStub.CreatedEventId), (attempt.Status, attempt.Booking?.CalendarEventId));
        Assert.Equal(new MeetingBooking(MeetingBookingOutcome.Booked, new MeetingSlot(MondayAtTen, MondayAtTen.AddMinutes(30)), Louise, DirectoryStub.CreatedEventId), attempt.Booking);
        Assert.EndsWith($"/users/{LouiseId}/events", graph.LastUri!.AbsolutePath, StringComparison.Ordinal);
        using var body = JsonDocument.Parse(graph.LastBody!);
        var meeting = body.RootElement;
        Assert.Equal(("2026-10-26T10:00:00", "Romance Standard Time"), DateTimeIn(meeting.GetProperty("start")));
        Assert.Equal(("2026-10-26T10:30:00", "Romance Standard Time"), DateTimeIn(meeting.GetProperty("end")));
        Assert.False(meeting.GetProperty("isOnlineMeeting").GetBoolean());
        Assert.Equal(AttemptId.ToString(), meeting.GetProperty("transactionId").GetString());
        Assert.False(meeting.GetProperty("allowNewTimeProposals").GetBoolean());
        Assert.False(meeting.TryGetProperty("attendees", out _));
        Assert.False(meeting.TryGetProperty("location", out _));
        Assert.Equal("Økonomitjek med Finobo / Åse Bjørnholm", meeting.GetProperty("subject").GetString());
        Assert.Equal("html", meeting.GetProperty("body").GetProperty("contentType").GetString());
    }

    // Friday 23 October is still summer time, so its wall-clock time is two hours ahead of UTC, not one.
    [Fact]
    public async Task A_summer_time_meeting_is_created_at_its_Danish_wall_clock_time()
    {
        using var graph = Booking(_ => Task.FromResult(DirectoryStub.Response(HttpStatusCode.Created)));

        await SchedulerFor(graph).BookAsync(
            AttemptId, Attendee, At("2026-10-23T10:00:00+02:00"), (_, _, _) => Task.FromResult(MeetingReservationAnswer.Reserved(Louise)), Cancellation);

        using var body = JsonDocument.Parse(graph.LastBody!);
        Assert.Equal(("2026-10-23T10:00:00", "Romance Standard Time"), DateTimeIn(body.RootElement.GetProperty("start")));
    }

    [Fact]
    public async Task The_reservation_is_told_when_the_recheck_began()
    {
        var clock = new MovableClock(Now);
        using var socket = Elapsing(clock, Schedule(DayView(), DayView(TenOClock), DayView()));
        using var http = MeetingsGraphStartup.GraphHttp(socket);
        DateTimeOffset? readStartedAt = null;

        await ThroughGraphMiddleware(http, clock).BookAsync(
            AttemptId,
            Attendee,
            MondayAtTen,
            (_, _, startedAt) =>
            {
                readStartedAt = startedAt;
                return Task.FromResult(Refusal);
            },
            Cancellation);

        Assert.Equal(Now, readStartedAt);
    }

    [Fact]
    public async Task A_meetings_start_is_read_in_utc_from_its_event_in_the_consultants_calendar()
    {
        using var graph = DirectoryStub.Replying(EventStartingAt("2026-10-26T09:00:00.0000000", "UTC"));

        var startsAt = await SchedulerFor(graph).FindMeetingStartAsync(Louise.Id, DirectoryStub.CreatedEventId, Cancellation);

        Assert.Equal(MondayAtTen, startsAt);
        Assert.EndsWith($"/users/{LouiseId}/events/{DirectoryStub.CreatedEventId}", Uri.UnescapeDataString(graph.LastUri!.AbsolutePath), StringComparison.Ordinal);
        Assert.Equal("?$select=start", Uri.UnescapeDataString(graph.LastUri.Query));
    }

    [Fact]
    public async Task A_meeting_whose_event_is_gone_has_no_start()
    {
        using var graph = DirectoryStub.Returning(
            HttpStatusCode.NotFound, "application/json", $$$"""{"error":{"code":"{{{GraphMeetingScheduler.ItemNotFound}}}","message":"Not found"}}""");

        Assert.Null(await SchedulerFor(graph).FindMeetingStartAsync(Louise.Id, DirectoryStub.CreatedEventId, Cancellation));
    }

    // A 404 with another code, as for a mailbox Graph refuses, and a start in another zone fail rather than read as gone or moved.
    [Theory]
    [InlineData("UTC", HttpStatusCode.NotFound, $"Graph failed with status 404 and code {DirectoryStub.RefusalCode}, saying \"{DirectoryStub.RefusalMessage}\"")]
    [InlineData("Romance Standard Time", HttpStatusCode.OK, "Graph answered the event without a start in UTC")]
    public async Task A_meeting_lookup_graph_refuses_or_answers_without_a_utc_start_answers_502(string timeZone, HttpStatusCode status, string cause)
    {
        using var graph = status == HttpStatusCode.OK
            ? DirectoryStub.Replying(EventStartingAt("2026-10-26T10:00:00.0000000", timeZone))
            : DirectoryStub.Answering(status);

        var failure = await Assert.ThrowsAsync<BadGatewayException>(
            () => SchedulerFor(graph).FindMeetingStartAsync(Louise.Id, DirectoryStub.CreatedEventId, Cancellation));

        Assert.Equal((MeetingMessages.CalendarReadFailed, cause), (failure.Message, Assert.IsType<GraphFailureException>(failure.InnerException).Message));
    }

    [Fact]
    public async Task A_caller_who_leaves_after_the_reservation_does_not_cancel_the_creation()
    {
        using var graph = Booking(_ => Task.FromResult(DirectoryStub.Response(HttpStatusCode.Created)));
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);

        var attempt = await SchedulerFor(graph).BookAsync(
            AttemptId,
            Attendee,
            MondayAtTen,
            async (_, _, _) =>
            {
                await caller.CancelAsync();
                return MeetingReservationAnswer.Reserved(Louise);
            },
            caller.Token);

        Assert.Equal(MeetingBookingStatus.Booked, attempt.Status);
    }

    // A 403 is a mailbox outside the Exchange scope; as a 502 it reaches Sentry with Graph's status, code and message.
    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task A_refused_creation_is_rejected_with_its_status_and_answers_502(HttpStatusCode status)
    {
        using var graph = Booking(_ => Task.FromResult(DirectoryStub.Response(status)));

        var attempt = await BookAsync(SchedulerFor(graph));

        Assert.Equal((MeetingBookingStatus.Rejected, (int?)status), (attempt.Status, attempt.HttpStatus));
        var failure = Assert.IsType<BadGatewayException>(attempt.Failure);
        Assert.Equal(MeetingMessages.BookingRefused, failure.Message);
        Assert.Equal(
            $"Graph failed with status {(int)status} and code {DirectoryStub.RefusalCode}, saying \"{DirectoryStub.RefusalMessage}\"",
            Assert.IsType<GraphFailureException>(failure.InnerException).Message);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    public async Task A_creation_failing_with_a_5xx_is_unknown_with_its_status_and_answers_504(HttpStatusCode status)
    {
        using var graph = Booking(_ => Task.FromResult(DirectoryStub.Response(status)));

        var attempt = await BookAsync(SchedulerFor(graph));

        AssertNotConfirmed(attempt);
        Assert.Equal((int)status, attempt.HttpStatus);
        Assert.IsType<GraphFailureException>(attempt.Failure!.InnerException);
    }

    [Fact]
    public async Task A_creation_whose_connection_is_lost_is_unknown()
    {
        using var graph = Booking(_ => Task.FromException<HttpResponseMessage>(new HttpRequestException("connection reset")));

        AssertNotConfirmed(await BookAsync(SchedulerFor(graph)));
    }

    // The SDK fails before the status is seen, so even a 4xx stays unknown.
    [Theory]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task A_creation_answered_with_a_body_the_sdk_cannot_parse_is_unknown_without_its_text(HttpStatusCode status)
    {
        using var graph = Booking(_ => Task.FromResult(new HttpResponseMessage(status)
        {
            Content = new StringContent("<html>502 for louise@finobo.dk</html>", Encoding.UTF8, "text/html"),
        }));

        var attempt = await BookAsync(SchedulerFor(graph));

        AssertNotConfirmed(attempt);
        Assert.Null(Assert.IsType<GraphFailureException>(attempt.Failure!.InnerException).InnerException);
        Assert.DoesNotContain("louise", attempt.Failure.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_creation_answered_without_the_events_id_is_unknown()
    {
        using var graph = Booking(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Created)
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json"),
        }));

        var attempt = await BookAsync(SchedulerFor(graph));

        AssertNotConfirmed(attempt);
        Assert.Null(attempt.Booking);
        Assert.Equal(
            "Graph answered the meeting's creation without an event id",
            Assert.IsType<GraphFailureException>(attempt.Failure!.InnerException).Message);
    }

    [Fact]
    public async Task A_creation_still_running_at_its_deadline_is_unknown()
    {
        var clock = new ManualClock(Now);
        var created = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var graph = Booking(token =>
        {
            created.TrySetResult();
            return DirectoryStub.HangAsync(token);
        });

        var booking = BookAsync(SchedulerFor(graph, clock));
        await created.Task.WaitAsync(TimeSpan.FromSeconds(10), Cancellation);
        clock.Advance(Timeouts.GraphMeetingCreate);

        AssertNotConfirmed(await booking.WaitAsync(AfterTheDeadline, Cancellation));
    }

    [Fact]
    public async Task A_creation_with_no_token_answers_502_without_sending_it()
    {
        var tokens = 0;

        // A token for the members and the free/busy, and none for the meeting.
        var credential = DelegatedTokenCredential.Create((_, _) => ++tokens <= 2
            ? new AccessToken("token", DateTimeOffset.MaxValue)
            : throw new CredentialUnavailableException("No managed identity is available."));
        using var graph = Booking(_ => Task.FromResult(DirectoryStub.Response(HttpStatusCode.Created)));
        using var http = new HttpClient(graph.Socket, disposeHandler: false);

        var failure = await Assert.ThrowsAsync<BadGatewayException>(() => BookAsync(SigningIn(http, credential)));

        Assert.Equal(MeetingMessages.BookingNotSent, failure.Message);
        Assert.IsType<CredentialUnavailableException>(failure.InnerException);
        Assert.Equal(2, graph.Calls);
    }

    // Graph's 401 asking for new claims makes the SDK sign in again and resend, after a 503 that may have created the meeting.
    [Fact]
    public async Task A_creation_whose_token_fails_on_a_resend_after_a_5xx_is_unknown()
    {
        var tokens = 0;

        // Tokens for the members, the free/busy and the meeting's first send, and none for the claims Graph asks for.
        var credential = DelegatedTokenCredential.Create((_, _) => ++tokens <= 3
            ? new AccessToken("token", DateTimeOffset.MaxValue)
            : throw new CredentialUnavailableException("No managed identity is available."));
        var sends = 0;
        using var graph = Booking(_ => sends++ == 0 ? Throttled(HttpStatusCode.ServiceUnavailable) : Task.FromResult(ClaimsChallenge()));
        using var http = GraphClientFactory.Create(finalHandler: graph.Socket);

        var attempt = await BookAsync(SigningIn(http, credential));

        AssertNotConfirmed(attempt);
        var cause = Assert.IsType<GraphFailureException>(attempt.Failure!.InnerException);
        Assert.Equal("The call to Graph did not finish; Graph answered 503, 401", cause.Message);
        Assert.IsType<CredentialUnavailableException>(cause.InnerException);
        Assert.Equal((2, 4, (int?)401), (sends, tokens, attempt.HttpStatus));
    }

    // Retry-After 0, so every resend fits the deadline; a 5xx on any send may have created the meeting, so a 429 or 400 after it does not reject it.
    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, HttpStatusCode.TooManyRequests, 4, MeetingBookingStatus.Rejected, false)]
    [InlineData(HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable, 4, MeetingBookingStatus.Unknown, false)]
    [InlineData(HttpStatusCode.GatewayTimeout, HttpStatusCode.GatewayTimeout, 4, MeetingBookingStatus.Unknown, false)]
    [InlineData(HttpStatusCode.ServiceUnavailable, HttpStatusCode.TooManyRequests, 4, MeetingBookingStatus.Unknown, false)]
    [InlineData(HttpStatusCode.ServiceUnavailable, HttpStatusCode.BadRequest, 2, MeetingBookingStatus.Unknown, true)]
    public async Task A_creation_resent_without_a_wait_is_unknown_after_any_5xx_with_its_last_status_and_graphs_message_unless_its_resends_are_spent(
        HttpStatusCode first,
        HttpStatusCode then,
        int expectedSends,
        MeetingBookingStatus expected,
        bool quotesGraphsMessage)
    {
        var sends = 0;
        using var graph = Booking(_ => Throttled(sends++ == 0 ? first : then));
        using var http = GraphClientFactory.Create(finalHandler: graph.Socket);

        var attempt = await BookAsync(ThroughGraphMiddleware(http));

        Assert.Equal((expectedSends, expected, (int?)then), (sends, attempt.Status, attempt.HttpStatus));
        Assert.Equal(
            quotesGraphsMessage,
            Assert.IsType<GraphFailureException>(attempt.Failure!.InnerException).Message.Contains(DirectoryStub.RefusalMessage, StringComparison.Ordinal));
    }

    // The SDK waits out Retry-After, or its 3- then 6-second backoff without one, in real time, which no injected clock
    // winds, so the deadline runs in real time too and a case costs up to 4 seconds.
    [Theory]
    [InlineData(10, 1)]
    [InlineData(null, 2)]
    [InlineData(2, 3)]
    public async Task A_throttled_creation_whose_resends_would_outlast_the_deadline_is_rejected_with_the_429_and_answers_502(
        int? retryAfterSeconds,
        int expectedSends)
    {
        var sends = 0;
        using var graph = Booking(_ =>
        {
            sends++;
            return Task.FromResult(retryAfterSeconds is { } seconds
                ? DirectoryStub.Throttled(HttpStatusCode.TooManyRequests, TimeSpan.FromSeconds(seconds))
                : DirectoryStub.Response(HttpStatusCode.TooManyRequests));
        });
        using var http = GraphClientFactory.Create(finalHandler: graph.Socket);

        var attempt = await BookAsync(ThroughGraphMiddleware(http));

        Assert.Equal((MeetingBookingStatus.Rejected, (int?)429, expectedSends), (attempt.Status, attempt.HttpStatus, sends));
        Assert.Equal(MeetingMessages.BookingRefused, Assert.IsType<BadGatewayException>(attempt.Failure).Message);
    }

    // Two 2-second waits stay within the limit, so a creation Graph takes on the third send still books; each case waits 4 seconds.
    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task A_creation_whose_waits_fit_the_limit_is_booked_on_its_third_send(HttpStatusCode throttled)
    {
        var sends = 0;
        using var graph = Booking(_ => Task.FromResult(++sends < 3
            ? DirectoryStub.Throttled(throttled, TimeSpan.FromSeconds(2))
            : DirectoryStub.Response(HttpStatusCode.Created)));
        using var http = GraphClientFactory.Create(finalHandler: graph.Socket);

        var attempt = await BookAsync(ThroughGraphMiddleware(http));

        Assert.Equal((MeetingBookingStatus.Booked, 3), (attempt.Status, sends));
    }

    // The 503 may have created the meeting, so a 429 the limit stops resending after it does not reject the creation.
    [Fact]
    public async Task A_creation_stopped_on_a_429_after_a_5xx_is_unknown_with_the_429()
    {
        var sends = 0;
        using var graph = Booking(_ => Task.FromResult(sends++ == 0
            ? DirectoryStub.Throttled(HttpStatusCode.ServiceUnavailable, TimeSpan.Zero)
            : DirectoryStub.Throttled(HttpStatusCode.TooManyRequests, TimeSpan.FromSeconds(10))));
        using var http = GraphClientFactory.Create(finalHandler: graph.Socket);

        var attempt = await BookAsync(ThroughGraphMiddleware(http));

        AssertNotConfirmed(attempt);
        Assert.Equal((2, (int?)429), (sends, attempt.HttpStatus));
    }

    [Fact]
    public async Task A_photo_is_a_data_uri_of_the_content_type_graph_answered()
    {
        using var graph = DirectoryStub.Returning(HttpStatusCode.OK, "image/png", PhotoBytes);

        var photo = await SchedulerFor(graph).GetPhotoAsync(Louise.Id, Cancellation);

        Assert.Equal($"data:image/png;base64,{Convert.ToBase64String(Encoding.UTF8.GetBytes(PhotoBytes))}", photo);
        Assert.EndsWith($"/users/{LouiseId}/photos/96x96/$value", Uri.UnescapeDataString(graph.LastUri!.AbsolutePath), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_consultant_without_a_photo_has_none()
    {
        using var graph = DirectoryStub.Answering(HttpStatusCode.NotFound);

        Assert.Null(await SchedulerFor(graph).GetPhotoAsync(Louise.Id, Cancellation));
    }

    // Through Graph's own middleware, as production calls it: a 429 or 503 spends the SDK's resends, whose raw-body text the cause leaves out.
    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "application/json", PhotoBytes, "Graph answered the photo without an image; Graph answered 403")]
    [InlineData(HttpStatusCode.OK, "text/html", PhotoBytes, "Graph answered the photo without an image; Graph answered 200")]
    [InlineData(HttpStatusCode.OK, "image/jpeg", "", "Graph answered the photo without an image; Graph answered 200")]
    [InlineData(HttpStatusCode.TooManyRequests, "application/json", PhotoBytes, "Graph failed with status 429 and code ; Graph answered 429, 429, 429, 429")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "application/json", PhotoBytes, "Graph failed with status 503 and code ; Graph answered 503, 503, 503, 503")]
    public async Task An_answer_but_an_image_or_a_404_fails_with_graphs_statuses_alone(HttpStatusCode status, string mediaType, string body, string cause)
    {
        using var graph = DirectoryStub.ReplyingThen(_ => Task.FromResult(ResendingAnswer(status, mediaType, body)));
        using var http = MeetingsGraphStartup.GraphHttp(graph.Socket);

        var failure = await Assert.ThrowsAsync<BadGatewayException>(() => ThroughGraphMiddleware(http).GetPhotoAsync(Louise.Id, Cancellation));

        Assert.Equal((GraphMeetingScheduler.PhotoReadFailed, cause), (failure.Message, Assert.IsType<GraphFailureException>(failure.InnerException).Message));
    }

    // Louise's mailbox already has every slot taken, so the creation waits for one until its deadline.
    [Fact]
    public async Task A_creation_that_never_got_a_slot_in_its_mailbox_answers_502_without_sending_it()
    {
        var clock = new ManualClock(Now);
        using var socket = Recheck(_ => null);
        using var http = MeetingsGraphStartup.GraphHttp(socket);
        var fillers = FillLouisesMailbox(http);

        var booking = BookAsync(ThroughGraphMiddleware(http, clock));
        await UntilAsync(() => clock.Armed.Contains(Timeouts.GraphMeetingCreate));
        clock.Advance(Timeouts.GraphMeetingCreate);

        var failure = await Assert.ThrowsAsync<BadGatewayException>(() => booking.WaitAsync(AfterTheDeadline, Cancellation));
        Assert.Equal(MeetingMessages.BookingNotSent, failure.Message);
        Assert.Equal(MailboxQueueHandler.Limit, socket.Paths.Count(path => path.EndsWith(LouiseEvents, StringComparison.Ordinal)));
        socket.Release();
        await Task.WhenAll(fillers);
    }

    // Louise's mailbox fills while the first send is on the wire, so the resend after its 503 waits for a slot until the deadline.
    [Fact]
    public async Task A_creation_whose_resend_never_got_a_slot_is_unknown_with_the_503_graph_answered()
    {
        var clock = new ManualClock(Now);
        HttpClient? client = null;
        List<Task<HttpResponseMessage>> fillers = [];
        using var socket = Recheck(request =>
        {
            if (request.Method != HttpMethod.Post || fillers.Count > 0)
            {
                return null;
            }

            fillers.AddRange(FillLouisesMailbox(client!));

            return DirectoryStub.Throttled(HttpStatusCode.ServiceUnavailable, TimeSpan.Zero);
        });
        using var http = MeetingsGraphStartup.GraphHttp(socket);
        client = http;

        var booking = BookAsync(ThroughGraphMiddleware(http, clock));

        // The last filler holds only once the 503 has freed the first send's slot, so the resend is waiting.
        await UntilAsync(() => socket.MostHeld == MailboxQueueHandler.Limit);
        clock.Advance(Timeouts.GraphMeetingCreate);
        var attempt = await booking.WaitAsync(AfterTheDeadline, Cancellation);

        AssertNotConfirmed(attempt);
        Assert.Equal((int?)503, attempt.HttpStatus);
        Assert.Equal(
            "The call to Graph did not finish; Graph answered 503",
            Assert.IsType<GraphFailureException>(attempt.Failure!.InnerException).Message);
        Assert.Equal(1 + MailboxQueueHandler.Limit, socket.Paths.Count(path => path.EndsWith(LouiseEvents, StringComparison.Ordinal)));
        socket.Release();
        await Task.WhenAll(fillers);
    }

    private static GraphMeetingScheduler SchedulerFor(
        DirectoryStub graph,
        TimeProvider? clock = null,
        ILogger<GraphMeetingScheduler>? logger = null,
        Random? random = null) =>
        new(
            graph.Graph,
            GroupId,
            random ?? Random.Shared,
            clock ?? new FixedClock(Now),
            logger ?? new RecordingLogger<GraphMeetingScheduler>());

    /// <summary>A scheduler over <paramref name="http"/>, as production builds its client: behind Graph's middleware, its retry handler included.</summary>
    private static GraphMeetingScheduler ThroughGraphMiddleware(
        HttpClient http,
        TimeProvider? clock = null,
        ILogger<GraphMeetingScheduler>? logger = null) =>
        new(
            new GraphServiceClient(http, new AnonymousAuthenticationProvider()),
            GroupId,
            Random.Shared,
            clock ?? new FixedClock(Now),
            logger ?? new RecordingLogger<GraphMeetingScheduler>());

    /// <summary>Graph's <paramref name="status"/> with <paramref name="body"/> as <paramref name="mediaType"/>, asking for an immediate resend.</summary>
    private static HttpResponseMessage ResendingAnswer(HttpStatusCode status, string mediaType, string body)
    {
        var response = new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, mediaType) };
        response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.Zero);

        return response;
    }

    /// <summary>A scheduler over <paramref name="http"/> that signs in with <paramref name="credential"/>.</summary>
    private static GraphMeetingScheduler SigningIn(HttpClient http, TokenCredential credential) =>
        new(
            new GraphServiceClient(http, credential),
            GroupId,
            Random.Shared,
            new FixedClock(Now),
            new RecordingLogger<GraphMeetingScheduler>());

    // Graph's 401 for a token without the claims it now asks for, base64 JSON in the challenge's claims parameter.
    private static HttpResponseMessage ClaimsChallenge()
    {
        var response = DirectoryStub.Response(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.Add(new AuthenticationHeaderValue(
            "Bearer", "error=\"insufficient_claims\", claims=\"eyJhY2Nlc3NfdG9rZW4iOnsibmJmIjp7ImVzc2VudGlhbCI6dHJ1ZX19fQ==\""));

        return response;
    }

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    /// <summary>The members and Monday's free/busy with Louise free at ten, then <paramref name="creation"/>, which holds a request it answers null.</summary>
    private static HoldingSocket Recheck(Func<HttpRequestMessage, HttpResponseMessage?> creation) =>
        new(request => request.RequestUri!.AbsolutePath switch
        {
            var path when path.EndsWith("/members", StringComparison.Ordinal) => Json(Members),
            var path when path.EndsWith("/getSchedule", StringComparison.Ordinal) => Json(Schedule(DayView(), DayView(TenOClock), DayView())),
            _ => creation(request),
        });

    /// <summary>The members, then <paramref name="schedule"/> for every free/busy, each answer winding <paramref name="clock"/> on, as a read takes time.</summary>
    private static HoldingSocket Elapsing(MovableClock clock, string schedule) =>
        new(request =>
        {
            clock.Advance(TimeSpan.FromSeconds(1));
            return Json(request.RequestUri!.AbsolutePath == MembersPath ? Members : schedule);
        });

    /// <summary>The members, then every free/busy send answered <paramref name="status"/>, asking for an immediate resend.</summary>
    private static HoldingSocket FreeBusyFailing(HttpStatusCode status) =>
        new(request => request.RequestUri!.AbsolutePath == MembersPath ? Json(Members) : DirectoryStub.Throttled(status, TimeSpan.Zero));

    /// <summary>The members, free/busy refused with 403 through Dennis's mailbox, and every other request held.</summary>
    private static HoldingSocket RefusedThroughDennisThenHeld() =>
        new(request => request.RequestUri!.AbsolutePath switch
        {
            MembersPath => Json(Members),
            var path when path == ScheduleThrough(DennisId) => DirectoryStub.Response(HttpStatusCode.Forbidden),
            _ => null,
        });

    private static string ScheduleThrough(string consultantId) => $"/v1.0/users/{consultantId}/calendar/getSchedule";

    private static List<Task<HttpResponseMessage>> FillLouisesMailbox(HttpClient http) =>
        [.. Enumerable.Range(0, MailboxQueueHandler.Limit).Select(_ => http.GetAsync(new Uri($"users/{LouiseId}/events", UriKind.Relative), Cancellation))];

    // The queue's wait has no hook, so a test polls for what shows it is waiting before it winds the clock.
    private static async Task UntilAsync(Func<bool> condition)
    {
        using var guard = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        guard.CancelAfter(TimeSpan.FromSeconds(10));

        while (!condition())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10), guard.Token);
        }
    }

    // Retry-After 0 keeps the retry handler's three resends instant.
    private static Task<HttpResponseMessage> Throttled(HttpStatusCode status) =>
        Task.FromResult(DirectoryStub.Throttled(status, TimeSpan.Zero));

    // The members and Monday's free/busy with Louise free at ten, then create for the meeting.
    private static DirectoryStub Booking(Func<CancellationToken, Task<HttpResponseMessage>> create) =>
        DirectoryStub.ReplyingThen(create, Members, Schedule(DayView(), DayView(TenOClock), DayView()));

    private static Task<MeetingBookingAttempt> BookAsync(GraphMeetingScheduler scheduler) =>
        scheduler.BookAsync(AttemptId, Attendee, MondayAtTen, (_, _, _) => Task.FromResult(MeetingReservationAnswer.Reserved(Louise)), Cancellation);

    /// <summary>The candidates a booking at <paramref name="startsAt"/>, Monday at ten by default, reserves with, before it is refused.</summary>
    private static async Task<IReadOnlyList<MeetingConsultant>> CandidatesAsync(GraphMeetingScheduler scheduler, DateTimeOffset? startsAt = null)
    {
        IReadOnlyList<MeetingConsultant>? offered = null;

        await scheduler.BookAsync(
            AttemptId,
            Attendee,
            startsAt ?? MondayAtTen,
            (_, candidates, _) =>
            {
                offered = candidates;
                return Task.FromResult(Refusal);
            },
            Cancellation);

        return offered ?? throw new InvalidOperationException("The booking never reserved.");
    }

    private static void AssertNotConfirmed(MeetingBookingAttempt attempt)
    {
        Assert.Equal(MeetingBookingStatus.Unknown, attempt.Status);
        Assert.Equal(MeetingMessages.BookingNotConfirmed, Assert.IsType<NotConfirmedException>(attempt.Failure).Message);
    }

    /// <summary>Monday's opening hours, busy except at <paramref name="freeAt"/>.</summary>
    private static string DayView(params int[] freeAt) =>
        string.Concat(Enumerable.Range(0, DayHalfHours).Select(index => freeAt.Contains(index) ? '0' : '2'));

    /// <summary>A month of half hours, busy except at <paramref name="freeAt"/>.</summary>
    private static string View(params int[] freeAt) =>
        string.Concat(Enumerable.Range(0, WindowHalfHours).Select(index => freeAt.Contains(index) ? '0' : '2'));

    private static string Schedule(string dennis, string louise, string mette) =>
        $$"""{"value":[{{Entry("dennis@finobo.dk", dennis)}},{{Entry("louise@finobo.dk", louise)}},{{Entry("mette@finobo.dk", mette)}}]}""";

    private static string EventStartingAt(string dateTime, string timeZone) =>
        $$$"""{"start":{"dateTime":"{{{dateTime}}}","timeZone":"{{{timeZone}}}"}}""";

    private static string Entry(string address, string view) => $$"""{"scheduleId":"{{address}}","availabilityView":"{{view}}"}""";

    /// <summary>An entry in error, whose view is free all month.</summary>
    private static string Failed(string address) =>
        $$$"""{"scheduleId":"{{{address}}}","availabilityView":"{{{new string('0', WindowHalfHours)}}}","error":{"message":"{{{FailedMessage(address)}}}","responseCode":"{{{FailedCode}}}"}}""";

    /// <summary>Graph's message on the entry in error for <paramref name="address"/>.</summary>
    private static string FailedMessage(string address) => $"Unable to resolve e-mail address {address}";

    private static (string?, string?) DateTimeIn(JsonElement value) =>
        (value.GetProperty("dateTime").GetString(), value.GetProperty("timeZone").GetString());

    private static DateTimeOffset At(string instant) => DateTimeOffset.Parse(instant, CultureInfo.InvariantCulture);
}
