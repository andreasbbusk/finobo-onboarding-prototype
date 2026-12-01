using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text.Json;
using Azure.Identity;
using FinoboPlatform.Core;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Meetings;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Graph;
using Microsoft.Graph.Models;
using Microsoft.Graph.Models.ODataErrors;
using Microsoft.Graph.Users.Item.Calendar.GetSchedule;
using Microsoft.Kiota.Abstractions;
using Microsoft.Kiota.Http.HttpClientLibrary.Middleware.Options;

namespace FinoboPlatform.Infrastructure.Meetings;

/// <summary>The consultant group's members, their free times and their meetings, over app-only Graph. See <c>docs/api/modules/meetings.md</c>.</summary>
internal sealed partial class GraphMeetingScheduler(
    GraphServiceClient graph,
    string consultantGroupId,
    Random random,
    TimeProvider clock,
    ILogger<GraphMeetingScheduler> logger) : IMeetingScheduler
{
    private const char Free = '0';

    private const string UtcZone = "UTC";

    // Windows' name for Europe/Copenhagen, the one Outlook shows a meeting's zone by.
    private const string DanishZone = "Romance Standard Time";

    private const string PhotoSize = "96x96";

    /// <summary>The message of the 502 a photo that could not be read throws.</summary>
    internal const string PhotoReadFailed = "The consultant's photo could not be read";

    /// <summary>Graph's code on the 404 for an event its organizer cancelled or deleted; a 404 with another, as for a mailbox it refuses, is a failure.</summary>
    internal const string ItemNotFound = "ErrorItemNotFound";

    /// <summary>The reason an unanswered calendar logs where Graph's free/busy has no entry for the consultant's address.</summary>
    internal const string NoEntry = "NoEntry";

    /// <summary>The reason an unanswered calendar logs where the consultant's mailbox refused the free/busy call.</summary>
    internal const string MailboxRefused = "MailboxRefused";

    /// <summary>Whether an unanswered calendar's reason is ours to fix, a mailbox outside our Exchange scope or an address Graph has no entry for, rather than Graph's own code for a fault on Microsoft's side.</summary>
    internal static bool IsOurFault(string? reason) => reason is MailboxRefused or NoEntry;

    /// <summary>How long a month's free times are answered from memory before Graph is asked again.</summary>
    // The refresh's interval plus its longest run, so a run started on time replaces an entry before it expires, however slow.
    internal static readonly TimeSpan FreeTimesLifetime = MeetingFreeTimesRefresh.Interval + MeetingFreeTimesRefresh.Schedule.MaxRuntime;

    // shortcut: in the process, so each replica would keep its own and a past month's entry stays until a restart;
    // share it when a second replica runs.
    private readonly ConcurrentDictionary<DateOnly, (DateTimeOffset ExpiresAt, MeetingFreeTimes FreeTimes)> _freeTimes = new();

    /// <summary>Each consultant's free half hours in the month's whole opening hours, read from Graph at most once per <see cref="FreeTimesLifetime"/>.</summary>
    public async Task<MeetingFreeTimes> GetFreeTimesAsync(DateOnly month, CancellationToken cancellationToken)
    {
        if (_freeTimes.TryGetValue(month, out var cached) && cached.ExpiresAt > clock.GetUtcNow())
        {
            return cached.FreeTimes;
        }

        return (await ReadFreeTimesAsync(month, cancellationToken)).FreeTimes;
    }

    /// <summary>Reads the month's free times from Graph whether or not a kept read is still current, and keeps them as a read that missed would.</summary>
    /// <returns>The free times, and the consultants whose calendar was answered in error or not at all.</returns>
    internal async Task<(MeetingFreeTimes FreeTimes, IReadOnlyList<UnansweredCalendar> Unanswered)> ReadFreeTimesAsync(DateOnly month, CancellationToken cancellationToken)
    {
        var readStartedAt = clock.GetUtcNow();
        var window = MeetingHours.AllSlotsInMonth(month);
        var (calendars, unanswered) = await ReadAsync((statuses, token) => AvailabilityAsync(window, statuses, token), Timeouts.GraphMeetingRead, cancellationToken);
        var freeTimes = new MeetingFreeTimes(
            readStartedAt,
            [
                .. calendars.Select(consultant => new MeetingConsultantFreeTimes(
                    consultant.Consultant,
                    window.Where(slot => IsFree(consultant.View, window[0].StartsAt, slot)).Select(slot => slot.StartsAt).ToHashSet())),
            ]);

        // A failure, and a read no calendar answered, throw before this; one consultant's broken calendar must not turn the cache off for everyone.
        _freeTimes[month] = (clock.GetUtcNow() + FreeTimesLifetime, freeTimes);

        return (freeTimes, unanswered);
    }

    /// <summary>The group's direct members that have a mail address.</summary>
    public async Task<IReadOnlyList<MeetingConsultant>> GetConsultantsAsync(CancellationToken cancellationToken) =>
        [.. (await ReadAsync(MembersAsync, Timeouts.GraphMeetingRead, cancellationToken)).Select(member => member.Consultant)];

    /// <summary>A data URI of the consultant's photo; null where they have none.</summary>
    public Task<string?> GetPhotoAsync(Guid consultantId, CancellationToken cancellationToken) =>
        ReadAsync((statuses, token) => PhotoAsync(consultantId, statuses, token), Timeouts.GraphMeetingRead, cancellationToken, PhotoReadFailed);

    /// <summary>The event's start in UTC; null where Graph answers 404 <see cref="ItemNotFound"/>, as it does once the consultant cancelled or deleted it.</summary>
    public Task<DateTimeOffset?> FindMeetingStartAsync(Guid consultantId, string calendarEventId, CancellationToken cancellationToken) =>
        ReadAsync((statuses, token) => MeetingStartAsync(consultantId, calendarEventId, statuses, token), Timeouts.GraphMeetingBookingRead, cancellationToken);

    /// <summary>Books <paramref name="startsAt"/> in the calendar of whichever consultant free at it the reservation chose.</summary>
    public async Task<MeetingBookingAttempt> BookAsync(
        Guid attemptId,
        MeetingAttendee attendee,
        DateTimeOffset startsAt,
        Func<MeetingSlot, IReadOnlyList<MeetingConsultant>, DateTimeOffset, Task<MeetingReservationAnswer>> reserve,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reserve);

        var slot = MeetingHours.SlotAt(MeetingCalendar.InZone(startsAt));
        var readStartedAt = clock.GetUtcNow();
        var candidates = await ReadAsync((statuses, token) => CandidatesAsync(slot, statuses, token), Timeouts.GraphMeetingBookingRead, cancellationToken);
        var answer = await reserve(slot, candidates, readStartedAt);

        // A reservation answers either a consultant or a refusal.
        return answer.Refusal ?? await CreateAsync(attemptId, attendee, slot, answer.Consultant!);
    }

    // availabilityView holds one character per half hour from the window's start in absolute time, so a DST change moves nothing.
    private static bool IsFree(string view, DateTimeOffset windowStart, MeetingSlot slot)
    {
        var index = (int)((slot.StartsAt - windowStart) / MeetingHours.Length);

        return index < view.Length && view[index] == Free;
    }

    private static DateTimeTimeZone InUtc(DateTimeOffset instant) =>
        new() { DateTime = instant.UtcDateTime.ToString("s", CultureInfo.InvariantCulture), TimeZone = UtcZone };

    // The event, and so the customer's invitation, carries the Danish time zone instead of UTC.
    private static DateTimeTimeZone InDanishTime(DateTimeOffset instant) =>
        new() { DateTime = MeetingCalendar.InZone(instant).DateTime.ToString("s", CultureInfo.InvariantCulture), TimeZone = DanishZone };

    // No attendee: with one, Exchange sends the invitation inside the create, and the customer would wait for it.
    private static Event Meeting(Guid attemptId, MeetingAttendee attendee, MeetingSlot slot)
    {
        var invitation = MeetingInvitation.For(attendee);

        return new Event
        {
            Subject = invitation.Subject,
            Body = new ItemBody { ContentType = BodyType.Html, Content = invitation.Html },
            Start = InDanishTime(slot.StartsAt),
            End = InDanishTime(slot.EndsAt),

            // A phone call, so no Teams link.
            IsOnlineMeeting = false,

            // Graph answers a resend under the same id, as its SDK's retries are, with the event the first send created.
            TransactionId = attemptId.ToString(),

            // A time proposed in Outlook would move a meeting the attempt log never hears of.
            AllowNewTimeProposals = false,
        };
    }

    // Graph's statuses, code and message, or the SDK's exception type; the message can name the consultant, but only it says what failed.
    private static Exception Cause(Exception failure, List<HttpStatusCode> statuses) => failure switch
    {
        ApiException refused => GraphFailureException.Refused(refused, statuses),
        InvalidOperationException or JsonException => GraphFailureException.Unparsable(failure, statuses),
        _ when statuses.Count > 0 => GraphFailureException.Unfinished(failure, statuses),
        _ => failure,
    };

    // Without its id the meeting cannot be found again, so it is not confirmed.
    private static MeetingBookingAttempt BookedOrNotConfirmed(Event? created, MeetingSlot slot, MeetingConsultant consultant) =>
        created?.Id is { } eventId
            ? MeetingBookingAttempt.Booked(new MeetingBooking(MeetingBookingOutcome.Booked, slot, consultant, eventId))
            : NotConfirmed(GraphFailureException.NoEventId(), httpStatus: null);

    // The SDK's own resends on 429, 503 and 504, telling every status Graph answered: for the cause, and since a later answer does not undo a 5xx.
    private static RetryHandlerOption Resends(Action<HttpStatusCode> answered) =>
        new()
        {
            ShouldRetry = (_, _, answer) =>
            {
                answered(answer.StatusCode);

                return answer.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;
            },
        };

    private static MeetingBookingAttempt Rejected(ApiException refused, List<HttpStatusCode> statuses) =>
        MeetingBookingAttempt.NotBooked(
            MeetingBookingStatus.Rejected,
            new BadGatewayException(MeetingMessages.BookingRefused, GraphFailureException.Refused(refused, statuses)),
            refused.ResponseStatusCode);

    private static MeetingBookingAttempt NotConfirmed(Exception cause, int? httpStatus) =>
        MeetingBookingAttempt.NotBooked(
            MeetingBookingStatus.Unknown, new NotConfirmedException(MeetingMessages.BookingNotConfirmed, cause), httpStatus);

    // Read fresh, never cached, so a meeting a consultant put in Outlook after the free times were read refuses the slot.
    private async Task<IReadOnlyList<MeetingConsultant>> CandidatesAsync(MeetingSlot slot, List<HttpStatusCode> statuses, CancellationToken cancellationToken)
    {
        var day = MeetingHours.SlotsOn(MeetingCalendar.DayOf(slot.StartsAt));

        // Off-grid or out-of-window starts get no candidate here; a closed day is refused by the reservation.
        if (!day.Contains(slot) || !MeetingHours.IsBetweenNoticeAndHorizon(clock.GetUtcNow(), slot.StartsAt))
        {
            return [];
        }

        var (calendars, _) = await AvailabilityAsync(day, statuses, cancellationToken);

        // Most free half hours that day first, and a tie in random order, so no consultant is always the one picked.
        return
        [
            .. calendars
                .Where(consultant => IsFree(consultant.View, day[0].StartsAt, slot))
                .OrderByDescending(consultant => day.Count(daySlot => IsFree(consultant.View, day[0].StartsAt, daySlot)))
                .ThenBy(_ => random.Next())
                .Select(consultant => consultant.Consultant),
        ];
    }

    // A 404 is a consultant without a photo; any other answer but an image throws, so the stored photo stays.
    private async Task<string?> PhotoAsync(Guid consultantId, List<HttpStatusCode> statuses, CancellationToken cancellationToken)
    {
        // The SDK's stream drops the content type, so the handler takes Graph's answer; it runs on every answer, so Value is set.
        var responseHandler = new NativeResponseHandler();
        await GraphResends.AnsweredAsync(graph.Users[consultantId.ToString()].Photos[PhotoSize].Content.GetAsync(
            request =>
            {
                request.Options.Add(new ResponseHandlerOption { ResponseHandler = responseHandler });
                request.Options.Add(Resends(statuses.Add));
            },
            cancellationToken));
        using var answer = (HttpResponseMessage)responseHandler.Value!;

        if (answer.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        // The web shows it as an image, so nothing else is passed on, an empty body included.
        if (!answer.IsSuccessStatusCode || answer.Content.Headers.ContentType?.MediaType is not { } mediaType
            || !mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
            || await answer.Content.ReadAsByteArrayAsync(cancellationToken) is not { Length: > 0 } image)
        {
            throw new BadGatewayException(PhotoReadFailed, GraphFailureException.NoImage(statuses));
        }

        return $"data:{mediaType};base64,{Convert.ToBase64String(image)}";
    }

    // Only the start, asked for in UTC; a moved event answers its new start.
    private async Task<DateTimeOffset?> MeetingStartAsync(
        Guid consultantId,
        string calendarEventId,
        List<HttpStatusCode> statuses,
        CancellationToken cancellationToken)
    {
        Event? meeting;

        try
        {
            meeting = await ParsedAsync(
                graph.Users[consultantId.ToString()].Events[calendarEventId].GetAsync(
                    request =>
                    {
                        request.QueryParameters.Select = ["start"];
                        request.Headers.Add("Prefer", $"outlook.timezone=\"{UtcZone}\"");
                        request.Options.Add(Resends(statuses.Add));
                    },
                    cancellationToken),
                statuses);
        }
        catch (ODataError gone) when (gone.ResponseStatusCode == (int)HttpStatusCode.NotFound && gone.Error?.Code == ItemNotFound)
        {
            return null;
        }

        return meeting?.Start is { TimeZone: UtcZone, DateTime: { } start }
            && DateTime.TryParse(start, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var startsAt)
            ? new DateTimeOffset(startsAt)
            : throw new BadGatewayException(MeetingMessages.CalendarReadFailed, GraphFailureException.NoEventStart(statuses));
    }

    // Its own deadline, not the caller's token: a caller who leaves must not turn a meeting that may exist into a cancellation.
    private async Task<MeetingBookingAttempt> CreateAsync(Guid attemptId, MeetingAttendee attendee, MeetingSlot slot, MeetingConsultant consultant)
    {
        var meeting = Meeting(attemptId, attendee, slot);
        List<HttpStatusCode> statuses = [];
        var resends = Resends(statuses.Add);

        // The waits stop 1 s short of the deadline, leaving it for the last send, so a throttled creation, which created nothing, ends rejected.
        // The limit counts the waits only, not send time, and the SDK still waits when they add up to exactly the limit, so the whole deadline would be too late.
        resends.RetriesTimeLimit = Timeouts.GraphMeetingCreate - TimeSpan.FromSeconds(1);
        using var deadline = new CancellationTokenSource(Timeouts.GraphMeetingCreate, clock);

        try
        {
            var created = await GraphResends.AnsweredAsync(graph.Users[consultant.Id.ToString()].Events.PostAsync(
                meeting, request => request.Options.Add(resends), deadline.Token));

            return BookedOrNotConfirmed(created, slot, consultant);
        }
        // HttpClient wraps the queue's cancellation in its own, except where its own pending requests are cancelled.
        catch (Exception unsent) when (statuses.Count == 0
            && unsent is AuthenticationFailedException or MailboxWaitCanceledException or { InnerException: MailboxWaitCanceledException })
        {
            // With no token, or no slot in the mailbox's queue, before any send nothing was sent, so it is thrown and the attempt settles failed.
            throw new BadGatewayException(MeetingMessages.BookingNotSent, unsent);
        }
        catch (ApiException refused) when (refused.ResponseStatusCode is >= 400 and < 500 && !statuses.Exists(status => (int)status >= 500))
        {
            return Rejected(refused, statuses);
        }
        catch (Exception unconfirmed) when (unconfirmed is ApiException or HttpRequestException or OperationCanceledException
            or InvalidOperationException or JsonException or AuthenticationFailedException)
        {
            // Only a refusal on every send proves nothing was created; after a 5xx, a timeout, a lost connection, an unreadable answer or a token lost on a resend the meeting may exist.
            return NotConfirmed(
                Cause(unconfirmed, statuses), (unconfirmed as ApiException)?.ResponseStatusCode ?? (statuses is [.., var last] ? (int)last : null));
        }
    }

    // scheduleItems carry colleagues' meeting subjects, so only availabilityView is read; an entry in error counts as busy.
    private async Task<(IReadOnlyList<(MeetingConsultant Consultant, string View)> Calendars, IReadOnlyList<UnansweredCalendar> Unanswered)> AvailabilityAsync(
        IReadOnlyList<MeetingSlot> window,
        List<HttpStatusCode> statuses,
        CancellationToken cancellationToken)
    {
        var members = await MembersAsync(statuses, cancellationToken);
        var (entries, refusedConsultants) = await ScheduleAsync(members, window, statuses, cancellationToken);
        var answered = entries.Where(entry => entry.Error is null).ToList();

        // By address, not position: Graph promises no order, and an entry matching no member answers for no consultant.
        // A member whose mailbox refused the call stays unanswered, since the scope that refused it refuses a meeting there too.
        List<(MeetingConsultant Consultant, string View)> availability =
        [
            .. members.Where(member => !refusedConsultants.Contains(member.Consultant)).Join(
                answered,
                member => member.Mailbox,
                entry => entry.ScheduleId,
                (member, entry) => (member.Consultant, entry.AvailabilityView ?? string.Empty),
                StringComparer.OrdinalIgnoreCase),
        ];

        List<UnansweredCalendar> unanswered =
        [
            .. members
                .Where(member => !availability.Exists(calendar => calendar.Consultant == member.Consultant))
                .Select(member => Unanswered(member.Consultant, member.Mailbox, entries, refusedConsultants)),
        ];

        // Before the throw below, so Graph's message shows also when every calendar was answered in error.
        foreach (var calendar in unanswered)
        {
            LogUnansweredCalendar(calendar.ConsultantId, calendar.Reason, calendar.GraphMessage);
        }

        // With no consultant's calendar answered, a month without free times or a 409 would tell no one.
        if (availability.Count == 0)
        {
            throw new BadGatewayException(MeetingMessages.CalendarReadFailed, GraphFailureException.NoCalendarAnswered(entries.Count));
        }

        return (availability, unanswered);
    }

    // The answer through the next mailbox can still hold an entry for a refused consultant, so the refusal is checked first.
    private static UnansweredCalendar Unanswered(
        MeetingConsultant consultant,
        string mailbox,
        List<ScheduleInformation> entries,
        List<MeetingConsultant> refusedConsultants) =>
        refusedConsultants.Contains(consultant)
            ? new(consultant.Id, MailboxRefused, null)
            : entries.Find(entry => string.Equals(entry.ScheduleId, mailbox, StringComparison.OrdinalIgnoreCase)) switch
            {
                null => new(consultant.Id, NoEntry, null),
                { Error: var error } => new(consultant.Id, error?.ResponseCode, error?.Message),
            };

    private async Task<(List<ScheduleInformation> Entries, List<MeetingConsultant> RefusedConsultants)> ScheduleAsync(
        IReadOnlyList<(MeetingConsultant Consultant, string Mailbox)> members,
        IReadOnlyList<MeetingSlot> window,
        List<HttpStatusCode> statuses,
        CancellationToken cancellationToken)
    {
        // The call has to go through a mailbox in the Exchange scope, so it goes through each consultant's in Graph's order until one takes it.
        // shortcut: every uncached read waits its turn in that one mailbox's queue; spread the reads when the wait shows.
        // shortcut: nothing remembers a refusal, so a mailbox that keeps refusing adds a call to every read that asks Graph; remember it when that call shows in the reads' time.
        List<MeetingConsultant> refusedConsultants = [];

        foreach (var (consultant, _) in members.SkipLast(1))
        {
            try
            {
                return (await ScheduleThroughAsync(consultant), refusedConsultants);
            }
            catch (ApiException refused) when (refused.ResponseStatusCode is (int)HttpStatusCode.Forbidden or (int)HttpStatusCode.NotFound)
            {
                refusedConsultants.Add(consultant);
                LogMailboxRefused(refused.ResponseStatusCode, GraphFailureException.GraphMessage(refused));
            }
        }

        return (await ScheduleThroughAsync(members[^1].Consultant), refusedConsultants);

        // A new body for each send, since the SDK's backing store sends only what changed after a body's last send and a reused one goes out empty.
        async Task<List<ScheduleInformation>> ScheduleThroughAsync(MeetingConsultant consultant) =>
            (await ParsedAsync(
                graph.Users[consultant.Id.ToString()].Calendar.GetSchedule.PostAsGetSchedulePostResponseAsync(
                    FreeBusyRequest(members, window), request => request.Options.Add(Resends(statuses.Add)), cancellationToken),
                statuses))?.Value ?? [];
    }

    private static GetSchedulePostRequestBody FreeBusyRequest(
        IReadOnlyList<(MeetingConsultant Consultant, string Mailbox)> members,
        IReadOnlyList<MeetingSlot> window) =>
        new()
        {
            Schedules = [.. members.Select(member => member.Mailbox)],
            StartTime = InUtc(window[0].StartsAt),
            EndTime = InUtc(window[^1].EndsAt),
            AvailabilityViewInterval = (int)MeetingHours.Length.TotalMinutes,
        };

    // shortcut: one page of members and one getSchedule call hold 100 addresses each (101 gives ErrorMailboxDataArrayTooBig); page and batch past that.
    private async Task<IReadOnlyList<(MeetingConsultant Consultant, string Mailbox)>> MembersAsync(
        List<HttpStatusCode> statuses,
        CancellationToken cancellationToken)
    {
        var page = await ParsedAsync(
            graph.Groups[consultantGroupId].Members.GetAsync(
                request =>
                {
                    request.QueryParameters.Select = ["id", "givenName", "surname", "mail"];
                    request.Options.Add(Resends(statuses.Add));
                },
                cancellationToken),
            statuses);
        var members = page?.Value ?? [];

        // A member can be a group or a device too, and only a user with a mail can be invited.
        List<(MeetingConsultant Consultant, string Mailbox)> bookable =
        [
            .. members.OfType<User>()
                .Where(member => !string.IsNullOrWhiteSpace(member.Mail))
                .Select(member => (
                    new MeetingConsultant(Guid.Parse(member.Id!), member.GivenName ?? string.Empty, member.Mail, LastName: member.Surname),
                    member.Mail!)),
        ];

        // Graph leaves mail out without User.ReadBasic.All, and an empty calendar would tell no one.
        if (bookable.Count == 0)
        {
            throw new BadGatewayException(MeetingMessages.CalendarReadFailed, GraphFailureException.NoBookableMember(members.Count));
        }

        return bookable;
    }

    // Around the SDK call only, so an InvalidOperationException of our own still surfaces as the bug it is.
    // A gateway's HTML page, plain text or broken JSON fails to parse with these, and their messages can quote the body.
    private static async Task<T> ParsedAsync<T>(Task<T> request, List<HttpStatusCode> statuses)
    {
        try
        {
            return await GraphResends.AnsweredAsync(request);
        }
        catch (Exception unparsable) when (unparsable is InvalidOperationException or JsonException)
        {
            throw new BadGatewayException(MeetingMessages.CalendarReadFailed, GraphFailureException.Unparsable(unparsable, statuses));
        }
    }

    // A 403 is the identity lacking a right; as a 502 it reaches Sentry with every status the read's calls got and the last code.
    private async Task<T> ReadAsync<T>(
        Func<List<HttpStatusCode>, CancellationToken, Task<T>> read,
        TimeSpan timeLimit,
        CancellationToken cancellationToken,
        string failureMessage = MeetingMessages.CalendarReadFailed)
    {
        List<HttpStatusCode> statuses = [];
        using var timeout = new CancellationTokenSource(timeLimit, clock);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

        try
        {
            return await read(statuses, deadline.Token);
        }
        catch (Exception failure) when (failure is ApiException or HttpRequestException or AuthenticationFailedException
            || (failure is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new BadGatewayException(failureMessage, Cause(failure, statuses));
        }
    }

    // Graph's message beside its code, since a code such as 5016 says only that a proxy request failed; it can name the consultant.
    [LoggerMessage(
        EventId = 84,
        Level = LogLevel.Warning,
        Message = "Consultant {ConsultantId}'s calendar was not answered in free/busy ({Reason}: {GraphMessage}), so they count as busy")]
    private partial void LogUnansweredCalendar(Guid consultantId, string? reason, string? graphMessage);

    // Graph's message beside the status, since the status alone does not say why the mailbox refused; it can name the consultant.
    [LoggerMessage(
        EventId = 110,
        Level = LogLevel.Warning,
        Message = "A consultant's mailbox refused free/busy with {StatusCode} ({GraphMessage}), so it was asked through the next consultant's")]
    private partial void LogMailboxRefused(int statusCode, string? graphMessage);
}
