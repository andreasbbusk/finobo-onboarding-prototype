using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using FinoboPlatform.Api.Http;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.HubSpotUpload.Interfaces;
using FinoboPlatform.Core.Modules.Meetings;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;
using FinoboPlatform.Core.Telemetry;
using FinoboPlatform.Core.Telemetry.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Meetings;

/// <summary>
/// The two meetings endpoints on the real application, booking with a scripted proof. Both answer from the stub,
/// so these hold the contract rather than the times.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class MeetingsEndpointTests
{
    private const string SlotsPath = "/meetings/slots";

    private const string BookPath = "/meetings/book";

    private const string RequestedStart = "2026-11-03T09:00:00Z";

    private const string Photo = "data:image/jpeg;base64,cGhvdG8=";

    private const string MarketingGrantedConsents = """[{"consentType":"marketing_information","granted":true}]""";

    private static readonly TimeZoneInfo Copenhagen = TimeZoneInfo.FindSystemTimeZoneById("Europe/Copenhagen");

    private static readonly DateTimeOffset Start = DateTimeOffset.Parse(RequestedStart, CultureInfo.InvariantCulture);

    private static readonly MeetingBooking BookedMeeting =
        new(MeetingBookingOutcome.Booked, new MeetingSlot(Start, Start.AddMinutes(30)), Consultant: null);

    /// <summary>The scheduler's consultant's row, as a booking's answer reads it.</summary>
    private static readonly MeetingConsultant ConsultantRow = ScriptedMeetingScheduler.Consultant with { Photo = Photo };

    private static readonly TimeSpan LongestHostWait = TimeSpan.FromSeconds(10);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Slots_answer_200_for_the_current_month_by_default()
    {
        await using var host = MeetingsApiHost.Start();

        using var response = await host.Client.GetAsync(SlotsPath, Cancellation);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Europe/Copenhagen", body.RootElement.GetProperty("timeZone").GetString());
    }

    // Next month, since a month past the two-month horizon has no time to offer.
    [Fact]
    public async Task Slots_in_a_later_month_carry_the_copenhagen_offset_of_their_instant()
    {
        await using var host = MeetingsApiHost.Start();

        using var response = await host.Client.GetAsync($"{SlotsPath}?monthOffset=1", Cancellation);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));
        var slots = body.RootElement.GetProperty("slots").EnumerateArray()
            .Select(slot => (Start: slot.GetProperty("startsAt").GetDateTimeOffset(), End: slot.GetProperty("endsAt").GetDateTimeOffset()))
            .ToList();

        Assert.NotEmpty(slots);
        Assert.All(slots, slot =>
        {
            Assert.Equal(Copenhagen.GetUtcOffset(slot.Start), slot.Start.Offset);
            Assert.Equal(Copenhagen.GetUtcOffset(slot.End), slot.End.Offset);
            Assert.True(slot.Start < slot.End);
        });
    }

    // The stub's first and last days, so both ends of the range the closed days are read over count.
    [Fact]
    public async Task Slots_leave_out_the_closed_days_and_keep_every_other_day()
    {
        var freeTimes = await new StubMeetingScheduler(TimeProvider.System).GetFreeTimesAsync(
            MeetingCalendar.MonthStart(TimeProvider.System.GetUtcNow(), 1), Cancellation);
        var offered = freeTimes.Consultants[0].FreeStarts.Order().ToList();
        DateOnly[] closedDays = [MeetingCalendar.DayOf(offered[0]), MeetingCalendar.DayOf(offered[^1])];
        await using var host = MeetingsApiHost.Start(services: services =>
            services.AddSingleton<IMeetingClosedDayRepository>(new ScriptedMeetingClosedDayRepository(closedDays)));

        using var response = await host.Client.GetAsync($"{SlotsPath}?monthOffset=1", Cancellation);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));
        var starts = body.RootElement.GetProperty("slots").EnumerateArray().Select(slot => slot.GetProperty("startsAt").GetDateTimeOffset());

        Assert.NotEmpty(starts);
        Assert.Equal(offered.Where(start => !closedDays.Contains(MeetingCalendar.DayOf(start))), starts);
    }

    [Fact]
    public async Task A_day_closed_between_two_reads_is_left_out_of_the_second_and_refused_a_booking()
    {
        var closedDayRepository = new ScriptedMeetingClosedDayRepository();
        await using var host = MeetingsApiHost.Start(services: services => services.AddSingleton<IMeetingClosedDayRepository>(closedDayRepository));
        var startsBeforeClosing = await NextMonthsStartsAsync(host);
        var closedDay = MeetingCalendar.DayOf(startsBeforeClosing[0]);

        closedDayRepository.ClosedDays.Add(closedDay);
        var startsAfterClosing = await NextMonthsStartsAsync(host);
        using var booking = await BookAsync(host, Booking("startsAt", startsBeforeClosing[0].ToString("O", CultureInfo.InvariantCulture)));

        Assert.Equal(startsBeforeClosing.Where(start => MeetingCalendar.DayOf(start) != closedDay), startsAfterClosing);
        Assert.Equal(HttpStatusCode.Conflict, booking.StatusCode);
    }

    [Fact]
    public async Task Slots_answer_500_when_the_closed_days_cannot_be_read()
    {
        await using var host = MeetingsApiHost.Start(services: services =>
            services.AddSingleton<IMeetingClosedDayRepository>(new ScriptedMeetingClosedDayRepository { Failure = new InternalErrorException() }));

        using var response = await host.Client.GetAsync($"{SlotsPath}?monthOffset=1", Cancellation);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    }

    [Fact]
    public async Task Slots_answer_500_when_the_consultants_dates_cannot_be_read()
    {
        await using var host = MeetingsApiHost.Start(services: services =>
            services.AddSingleton<IFinoboConsultantRepository>(new ScriptedFinoboConsultantRepository { Failure = new InternalErrorException() }));

        using var response = await host.Client.GetAsync($"{SlotsPath}?monthOffset=1", Cancellation);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    }

    [Fact]
    public async Task Slots_of_a_month_past_the_horizon_answer_200_without_reading_the_closed_days()
    {
        await using var host = MeetingsApiHost.Start(services: services =>
            services.AddSingleton<IMeetingClosedDayRepository>(new ScriptedMeetingClosedDayRepository { Failure = new InvalidOperationException() }));

        using var response = await host.Client.GetAsync($"{SlotsPath}?monthOffset=12", Cancellation);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(body.RootElement.GetProperty("slots").EnumerateArray());
    }

    [Theory]
    [InlineData("?monthOffset=-1")]
    [InlineData("?monthOffset=13")]
    public async Task Slots_answer_400_for_a_month_outside_the_window(string query)
    {
        await using var host = MeetingsApiHost.Start();

        using var response = await host.Client.GetAsync(SlotsPath + query, Cancellation);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", (await ErrorEnvelopeView.ReadAsync(response)).Code);
    }

    [Fact]
    public async Task Book_answers_200_with_the_requested_time_booked_and_logs_the_attempt()
    {
        var attempts = new RecordingMeetingBookingRepository();
        var stubConsultants = await new StubMeetingScheduler(TimeProvider.System).GetConsultantsAsync(Cancellation);
        await using var host = MeetingsApiHost.Start(attempts, services =>
            services.AddSingleton<IFinoboConsultantRepository>(new ScriptedFinoboConsultantRepository { Consultants = stubConsultants }));

        using var response = await BookAsync(host, Booking());
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));

        var startsAt = body.RootElement.GetProperty("startsAt").GetDateTimeOffset();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("booked", body.RootElement.GetProperty("outcome").GetString());
        Assert.Equal(Start, startsAt);
        Assert.Equal(Copenhagen.GetUtcOffset(startsAt), startsAt.Offset);
        Assert.True(body.RootElement.GetProperty("endsAt").GetDateTimeOffset() > startsAt);
        Assert.Equal(stubConsultants[0].FirstName, body.RootElement.GetProperty("consultant").GetProperty("firstName").GetString());
        Assert.Single(attempts.Started);
        Assert.Equal(MeetingBookingStatus.Booked, Assert.Single(attempts.Settled).Status);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.Conflict)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    public async Task Book_answers_what_the_link_answered_when_the_attempt_cannot_be_settled(HttpStatusCode answered)
    {
        var attempts = new RecordingMeetingBookingRepository { SettleFailure = new InvalidOperationException() };
        var issues = new RecordingIssueReporter();
        await using var host = MeetingsApiHost.Start(attempts, services =>
        {
            services.AddSingleton<IIssueReporter>(issues);
            services.AddSingleton<IMeetingScheduler>(new ScriptedMeetingScheduler(AttemptAnswering(answered)));
        });

        using var response = await BookAsync(host, Booking());

        var issue = Assert.Single(issues.Captured);

        Assert.Equal(answered, response.StatusCode);
        Assert.Equal(IssueLevel.Error, issue.Level);
        Assert.Equal(new Dictionary<string, object?> { ["exceptionType"] = nameof(InvalidOperationException) }, issue.Context);
    }

    [Fact]
    public async Task Book_answers_what_the_link_answered_for_a_meeting_day_with_no_next_day()
    {
        var issues = new RecordingIssueReporter();
        await using var host = MeetingsApiHost.Start(services: services =>
        {
            services.AddSingleton<IIssueReporter>(issues);
            services.AddSingleton<IMeetingScheduler>(
                new ScriptedMeetingScheduler(AttemptAnswering(HttpStatusCode.GatewayTimeout)));
        });

        using var response = await BookAsync(host, Booking("startsAt", "9999-12-31T12:00:00+01:00"));

        Assert.Equal(HttpStatusCode.GatewayTimeout, response.StatusCode);
        Assert.Empty(issues.Captured);
    }

    [Fact]
    public async Task Book_answers_409_for_a_start_on_a_closed_day_and_sends_nothing()
    {
        var attempts = new RecordingMeetingBookingRepository();
        var scheduler = new ScriptedMeetingScheduler(MeetingBookingAttempt.Booked(BookedMeeting));
        await using var host = MeetingsApiHost.Start(attempts, services =>
        {
            services.AddSingleton<IMeetingScheduler>(scheduler);
            services.AddSingleton<IMeetingClosedDayRepository>(new ScriptedMeetingClosedDayRepository(MeetingCalendar.DayOf(Start)));
        });

        using var response = await BookAsync(host, Booking());

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("conflict", (await ErrorEnvelopeView.ReadAsync(response)).Code);
        Assert.Empty(scheduler.Attendees);

        // The reservation records a refused attempt blocked, so nothing is settled.
        Assert.Empty(attempts.Settled);
    }

    [Fact]
    public async Task Book_settles_the_attempt_failed_and_answers_500_when_the_closed_days_cannot_be_read()
    {
        var attempts = new RecordingMeetingBookingRepository();
        await using var host = MeetingsApiHost.Start(attempts, services =>
            services.AddSingleton<IMeetingClosedDayRepository>(new ScriptedMeetingClosedDayRepository { Failure = new InternalErrorException() }));

        using var response = await BookAsync(host, Booking());

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(MeetingBookingStatus.Failed, Assert.Single(attempts.Settled).Status);
    }

    [Fact]
    public async Task Book_settles_the_attempt_failed_and_answers_500_when_the_consultants_dates_cannot_be_read()
    {
        var attempts = new RecordingMeetingBookingRepository();
        await using var host = MeetingsApiHost.Start(attempts, services =>
            services.AddSingleton<IFinoboConsultantRepository>(new ScriptedFinoboConsultantRepository { Failure = new InternalErrorException() }));

        using var response = await BookAsync(host, Booking());

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(MeetingBookingStatus.Failed, Assert.Single(attempts.Settled).Status);
    }

    [Fact]
    public async Task Book_answers_the_consultants_first_name_and_photo()
    {
        var booking = BookedMeeting with { Consultant = ScriptedMeetingScheduler.Consultant };
        await using var host = MeetingsApiHost.Start(services: services =>
        {
            services.AddSingleton<IMeetingScheduler>(new ScriptedMeetingScheduler(MeetingBookingAttempt.Booked(booking)));
            services.AddSingleton<IFinoboConsultantRepository>(new ScriptedFinoboConsultantRepository { Consultants = [ConsultantRow] });
        });

        using var response = await BookAsync(host, Booking());
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(JsonNode.DeepEquals(
            JsonNode.Parse($$"""{"firstName":"Dennis","photo":"{{Photo}}"}"""),
            JsonNode.Parse(body.RootElement.GetProperty("consultant").GetRawText())));
    }

    [Fact]
    public async Task Book_queues_one_self_booking_with_the_bookers_email_and_the_booked_meeting()
    {
        var booking = BookedMeeting with { CalendarEventId = "AAMkAGI1AAAt9AHjAAA=" };
        var upload = new RecordingHubSpotUpload();
        await using var host = MeetingsApiHost.Start(services: services =>
        {
            services.AddSingleton<IMeetingScheduler>(new ScriptedMeetingScheduler(MeetingBookingAttempt.Booked(booking)));
            services.AddSingleton<IHubSpotUpload>(upload);
        });

        using var response = await BookAsync(host, Booking());
        await upload.SelfBooked.WaitAsync(LongestHostWait, Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(("aase@finobo.dk", booking), Assert.Single(upload.SelfBookings));
    }

    // Over Kestrel, because only it makes the host's stop wait for completion callbacks. Both sends are held, so an
    // answer that arrives did not wait for them, and the stop must wait until they are let go.
    [Fact]
    public async Task Book_answers_before_its_sends_which_run_side_by_side_and_hold_the_hosts_stop_until_they_finish()
    {
        var invitationSend = new TaskCompletionSource();
        var selfBookingSend = new TaskCompletionSource();
        var invitations = new HoldingMeetingInvitations { Send = invitationSend.Task };
        var upload = new RecordingHubSpotUpload { SelfBookingSend = selfBookingSend.Task };
        var booking = BookedMeeting with { Consultant = ScriptedMeetingScheduler.Consultant, CalendarEventId = "AAMkAGI1AAAt9AHjAAA=" };
        await using var host = MeetingsApiHost.Start(
            services: services =>
            {
                services.AddSingleton<IMeetingScheduler>(new ScriptedMeetingScheduler(MeetingBookingAttempt.Booked(booking)));
                services.AddSingleton<IMeetingInvitations>(invitations);
                services.AddSingleton<IHubSpotUpload>(upload);
            },
            overKestrel: true);

        using var response = await BookAsync(host, Booking()).WaitAsync(LongestHostWait, Cancellation);
        await Task.WhenAll(invitations.Invited, upload.SelfBooked).WaitAsync(LongestHostWait, Cancellation);
        var stopping = host.Services.GetRequiredService<IHost>().StopAsync(CancellationToken.None);
        await Assert.ThrowsAsync<TimeoutException>(() => stopping.WaitAsync(TimeSpan.FromSeconds(1), Cancellation));
        invitationSend.SetResult();
        selfBookingSend.SetResult();

        await stopping.WaitAsync(LongestHostWait, Cancellation);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Book_answers_200_already_booked_with_the_meeting_at_that_time_and_its_photo_and_queues_one_self_booking_without_booking()
    {
        var attempts = new RecordingMeetingBookingRepository
        {
            OpenBooking = new OpenMeetingBooking(MeetingBookingStatus.Booked, BookedMeeting.Slot, ScriptedMeetingScheduler.Consultant.Id),
        };
        var scheduler = new ScriptedMeetingScheduler(MeetingBookingAttempt.Booked(BookedMeeting));
        var upload = new RecordingHubSpotUpload();
        await using var host = MeetingsApiHost.Start(attempts, services =>
        {
            services.AddSingleton<IMeetingScheduler>(scheduler);
            services.AddSingleton<IFinoboConsultantRepository>(new ScriptedFinoboConsultantRepository { Consultants = [ConsultantRow] });
            services.AddSingleton<IHubSpotUpload>(upload);
        });

        using var response = await BookAsync(host, Booking());
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));
        await upload.SelfBooked.WaitAsync(LongestHostWait, Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("already_booked", body.RootElement.GetProperty("outcome").GetString());
        Assert.Equal(Start, body.RootElement.GetProperty("startsAt").GetDateTimeOffset());
        Assert.Equal(ScriptedMeetingScheduler.Consultant.FirstName, body.RootElement.GetProperty("consultant").GetProperty("firstName").GetString());
        Assert.Equal(Photo, body.RootElement.GetProperty("consultant").GetProperty("photo").GetString());
        Assert.Equal(
            ("aase@finobo.dk", new MeetingBooking(MeetingBookingOutcome.AlreadyBooked, BookedMeeting.Slot, ConsultantRow)),
            Assert.Single(upload.SelfBookings));
        Assert.Empty(scheduler.Attendees);
        Assert.Empty(attempts.Settled);
    }

    [Fact]
    public async Task Book_answers_already_booked_without_a_consultant_and_leaves_the_row_blocked_when_the_consultant_has_no_row()
    {
        var attempts = new RecordingMeetingBookingRepository
        {
            OpenBooking = new OpenMeetingBooking(MeetingBookingStatus.Booked, BookedMeeting.Slot, ScriptedMeetingScheduler.Consultant.Id),
        };
        var scheduler = new ScriptedMeetingScheduler(MeetingBookingAttempt.Booked(BookedMeeting));
        await using var host = MeetingsApiHost.Start(attempts, services => services.AddSingleton<IMeetingScheduler>(scheduler));

        using var response = await BookAsync(host, Booking());
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("already_booked", body.RootElement.GetProperty("outcome").GetString());
        Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("consultant").ValueKind);

        // The reservation recorded the attempt blocked, so a settle would only rewrite it.
        Assert.Empty(attempts.Settled);
    }

    // Not confirmed: the meeting may exist, but only a 200 counts as a booking.
    [Fact]
    public async Task Book_queues_no_self_booking_when_the_booking_fails()
    {
        var upload = new RecordingHubSpotUpload();
        await using var host = MeetingsApiHost.Start(services: services =>
        {
            services.AddSingleton<IHubSpotUpload>(upload);
            services.AddSingleton<IMeetingScheduler>(new ScriptedMeetingScheduler(
                MeetingBookingAttempt.NotBooked(MeetingBookingStatus.Unknown, new NotConfirmedException())));
        });

        using var response = await BookAsync(host, Booking());

        Assert.Equal(HttpStatusCode.GatewayTimeout, response.StatusCode);
        Assert.Empty(upload.SelfBookings);
    }

    [Theory]
    [InlineData("email", "a@b")]
    [InlineData("firstName", "")]
    [InlineData("startsAt", "tomorrow")]
    [InlineData("placement", "result_maybe")]
    public async Task Book_answers_400_for_a_field_the_contract_refuses(string field, string value)
    {
        await using var host = MeetingsApiHost.Start();

        using var response = await BookAsync(host, Booking(field, value));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("bad_request", (await ErrorEnvelopeView.ReadAsync(response)).Code);
    }

    [Theory]
    [InlineData(100, HttpStatusCode.OK)]
    [InlineData(101, HttpStatusCode.BadRequest)]
    public async Task Book_takes_an_email_of_at_most_100_characters(int length, HttpStatusCode expected)
    {
        await using var host = MeetingsApiHost.Start();

        using var response = await BookAsync(host, Booking("email", new string('a', length - "@finobo.dk".Length) + "@finobo.dk"));

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData(200, 200)]
    [InlineData(201, 200)]
    [InlineData(200, 201)]
    public async Task Book_drops_posthog_ids_over_200_characters_and_still_books(int distinctIdLength, int sessionIdLength)
    {
        var analytics = new RecordingAnalyticsClient();
        await using var host = MeetingsApiHost.Start(services: services => services.AddSingleton<IAnalyticsClient>(analytics));
        var distinctId = new string('p', distinctIdLength);
        var sessionId = new string('s', sessionIdLength);

        using var response = await BookAsync(host, Booking(), posthogIds: (distinctId, sessionId));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        if (distinctIdLength > 200)
        {
            Assert.Empty(analytics.Captured);
        }
        else
        {
            var captured = Assert.Single(analytics.Captured);
            Assert.Equal(distinctId, captured.DistinctId);
            Assert.Equal<object?>(sessionIdLength > 200 ? null : sessionId, captured.Properties?.GetValueOrDefault("$session_id"));
        }
    }

    [Theory]
    [InlineData("ph-1", "result_no", 1)]
    [InlineData("", "result_no", 0)]
    [InlineData("ph-1", null, 1)]
    public async Task Book_captures_the_booked_event_against_the_posthog_id_with_its_placement(
        string posthogDistinctId,
        string? placement,
        int expectedEvents)
    {
        var analytics = new RecordingAnalyticsClient();
        await using var host = MeetingsApiHost.Start(services: services => services.AddSingleton<IAnalyticsClient>(analytics));
        var body = JsonNode.Parse(Booking())!.AsObject();
        if (placement is not null)
        {
            body["placement"] = placement;
        }

        using var response = await BookAsync(host, body.ToJsonString(), posthogIds: (posthogDistinctId, "session-1"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(expectedEvents, analytics.Captured.Count);
        foreach (var captured in analytics.Captured)
        {
            Assert.Equal((posthogDistinctId, AnalyticsEvent.CalculatorMeetingBooked), (captured.DistinctId, captured.Name));
            Assert.Equal<object?>(placement, captured.Properties?.GetValueOrDefault("placement"));
            Assert.Equal("session-1", captured.Properties?["$session_id"]);
        }
    }

    [Theory]
    [InlineData("email")]
    [InlineData("startsAt")]
    [InlineData("consents")]
    public async Task Book_answers_400_without_a_required_field(string field)
    {
        await using var host = MeetingsApiHost.Start();

        using var response = await BookAsync(host, Booking(field, value: null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Book_answers_400_for_empty_consents()
    {
        await using var host = MeetingsApiHost.Start();

        using var response = await BookAsync(host, Booking("consents", new JsonArray()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("""[{"consentType":"marketing_information","granted":false}]""")]
    [InlineData("""[{"consentType":"customer_service_communication","granted":true}]""")]
    public async Task Book_answers_400_without_marketing_consent_and_books_nothing(string consents)
    {
        var scheduler = new ScriptedMeetingScheduler(MeetingBookingAttempt.Booked(BookedMeeting));
        var upload = new RecordingHubSpotUpload();
        await using var host = MeetingsApiHost.Start(services: services =>
        {
            services.AddSingleton<IMeetingScheduler>(scheduler);
            services.AddSingleton<IHubSpotUpload>(upload);
        });

        using var response = await BookAsync(host, Booking("consents", JsonNode.Parse(consents)));
        var error = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(("bad_request", MeetingMessages.MarketingConsentRequired), (error.Code, error.Message));
        Assert.Empty(scheduler.Attendees);
        Assert.Empty(upload.SelfBookings);
    }

    [Fact]
    public async Task Book_hands_the_scheduler_the_proved_number_and_the_marketing_consent()
    {
        var scheduler = new ScriptedMeetingScheduler(MeetingBookingAttempt.Booked(BookedMeeting));
        await using var host = MeetingsApiHost.Start(services: services => services.AddSingleton<IMeetingScheduler>(scheduler));

        using var response = await BookAsync(host, Booking());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var attendee = Assert.Single(scheduler.Attendees);
        Assert.Equal((OnboardingApiHost.ProofPhone, true), (attendee.Phone, attendee.HasMarketingConsent));
    }

    [Fact]
    public async Task Book_answers_403_without_a_proof_and_books_nothing()
    {
        var scheduler = new ScriptedMeetingScheduler(MeetingBookingAttempt.Booked(BookedMeeting));
        await using var host = MeetingsApiHost.Start(services: services => services.AddSingleton<IMeetingScheduler>(scheduler));
        using var request = OnboardingApiHost.Anonymous(HttpMethod.Post, BookPath, Booking());

        using var response = await host.Client.SendAsync(request, Cancellation);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(scheduler.Attendees);
    }

    [Fact]
    public async Task Book_answers_403_for_a_forged_proof_and_books_nothing()
    {
        var scheduler = new ScriptedMeetingScheduler(MeetingBookingAttempt.Booked(BookedMeeting));
        await using var host = MeetingsApiHost.Start(services: services => services.AddSingleton<IMeetingScheduler>(scheduler));

        using var response = await BookAsync(host, Booking(), proofToken: "forged-proof");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(scheduler.Attendees);
    }

    private static async Task<List<DateTimeOffset>> NextMonthsStartsAsync(PlatformApiHost host)
    {
        using var response = await host.Client.GetAsync($"{SlotsPath}?monthOffset=1", Cancellation);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));

        return [.. body.RootElement.GetProperty("slots").EnumerateArray().Select(slot => slot.GetProperty("startsAt").GetDateTimeOffset())];
    }

    private static MeetingBookingAttempt AttemptAnswering(HttpStatusCode status) =>
        status switch
        {
            HttpStatusCode.Conflict => MeetingBookingAttempt.NotBooked(MeetingBookingStatus.Rejected, new ConflictException()),
            HttpStatusCode.BadGateway => MeetingBookingAttempt.NotBooked(MeetingBookingStatus.Rejected, new BadGatewayException()),
            HttpStatusCode.GatewayTimeout => MeetingBookingAttempt.NotBooked(MeetingBookingStatus.Unknown, new NotConfirmedException()),
            _ => MeetingBookingAttempt.Booked(BookedMeeting),
        };

    /// <summary>A valid booking body, with one field replaced, or dropped when <paramref name="value"/> is null.</summary>
    private static string Booking(string? field = null, JsonNode? value = null)
    {
        var body = new JsonObject
        {
            ["firstName"] = "Åse",
            ["lastName"] = "Bjørnholm",
            ["email"] = "aase@finobo.dk",
            ["startsAt"] = RequestedStart,
            ["consents"] = JsonNode.Parse(MarketingGrantedConsents),
        };

        if (field is not null && value is not null)
        {
            body[field] = value;
        }
        else if (field is not null)
        {
            body.Remove(field);
        }

        return body.ToJsonString();
    }

    private static async Task<HttpResponseMessage> BookAsync(
        PlatformApiHost host,
        string body,
        string proofToken = ScriptedPhoneVerifiedProofReader.SignedToken,
        (string DistinctId, string SessionId)? posthogIds = null)
    {
        using var request = OnboardingApiHost.Proved(HttpMethod.Post, BookPath, body, proofToken);

        // As the web tier forwards them for a caller with statistics consent.
        if (posthogIds is var (distinctId, sessionId))
        {
            request.Headers.Add(PlatformHeaders.PosthogDistinctId, distinctId);
            request.Headers.Add(PlatformHeaders.PosthogSessionId, sessionId);
        }

        return await host.Client.SendAsync(request, Cancellation);
    }
}
