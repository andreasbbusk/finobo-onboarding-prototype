using System.Linq.Expressions;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Meetings;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Persistence.Meetings;

/// <summary><c>platform.meeting_booking</c>, each call in its own backend scope.</summary>
internal sealed partial class MeetingBookingRepository(
    PlatformScopeFactory scopes,
    ILogger<MeetingBookingRepository> logger,
    TimeProvider clock) : IMeetingBookingRepository
{
    private const string Pending = "pending";

    private const string StoreFailed = "The booking attempt could not be recorded";

    private const string ReadFailed = "The booking attempts could not be read";

    /// <summary>The <c>pg_advisory_xact_lock</c> key of a reservation: "meeting" in ASCII, so no unrelated lock picks it by chance.</summary>
    private const long ReservationLock = 0x6D656574696E67;

    private static readonly string Booked = MeetingBookingStatusText.Of(MeetingBookingStatus.Booked);

    private static readonly string Unknown = MeetingBookingStatusText.Of(MeetingBookingStatus.Unknown);

    private static readonly string Blocked = MeetingBookingStatusText.Of(MeetingBookingStatus.Blocked);

    private static readonly string Cancelled = MeetingBookingStatusText.Of(MeetingBookingStatus.Cancelled);

    /// <summary>The statuses of an attempt whose meeting exists or may exist.</summary>
    private static readonly string[] OpenStatuses = [Booked, Unknown];

    /// <summary>How long before a calendar read a booked attempt settled still holds its consultant.</summary>
    // Covers the moment free/busy takes to show a new meeting, and skew between the clocks that stamp a settle and a read.
    private static readonly TimeSpan ReadMargin = TimeSpan.FromMinutes(1);

    /// <inheritdoc/>
    public async Task StartAsync(PendingMeetingBooking pendingAttempt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pendingAttempt);

        var now = clock.GetUtcNow().UtcDateTime;
        var started = await scopes.RunAsBackendAsync(
            database => TryInsertPendingAsync(database, pendingAttempt, now, cancellationToken),
            LogStoreFailed,
            StoreFailed,
            cancellationToken);

        // Thrown once the scope has committed the blocked row, which a throw inside it would roll back.
        if (!started)
        {
            throw new InProgressException();
        }
    }

    /// <inheritdoc/>
    public Task<MeetingConsultantChoice> ReserveAsync(
        PendingMeetingBooking pendingAttempt,
        MeetingSlot requestedSlot,
        IReadOnlyList<MeetingConsultant> candidates,
        DateTimeOffset readStartedAt,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pendingAttempt);
        ArgumentNullException.ThrowIfNull(requestedSlot);
        ArgumentNullException.ThrowIfNull(candidates);

        var now = clock.GetUtcNow().UtcDateTime;

        return scopes.RunAsBackendAsync(
            database => ReserveOrBlockAsync(
                database, pendingAttempt, requestedSlot, candidates, readStartedAt.UtcDateTime, expiresAt.UtcDateTime, now, cancellationToken),
            LogStoreFailed,
            StoreFailed,
            cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<MeetingConsultantHold>> ListHoldsAsync(
        DateTimeOffset startsAt,
        DateTimeOffset endsAt,
        DateTimeOffset readStartedAt,
        CancellationToken cancellationToken)
    {
        // A row with no consultant was never reserved, so it holds no one.
        var rows = await scopes.RunAsBackendAsync(
            database => database.MeetingBookings
                .AsNoTracking()
                .Where(HoldsBeyondRead(readStartedAt.UtcDateTime))
                .Where(Overlapping(startsAt.UtcDateTime, endsAt.UtcDateTime))
                .Where(row => row.ConsultantId != null)
                .Select(row => new { row.ConsultantId, row.StartsAt, row.EndsAt })
                .ToListAsync(cancellationToken),
            LogReadFailed,
            ReadFailed,
            cancellationToken);

        // The filter matched on the consultant and the end, so the row has both.
        return [.. rows.Select(row => new MeetingConsultantHold(row.ConsultantId!.Value, new MeetingSlot(InZone(row.StartsAt), InZone(row.EndsAt!.Value))))];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<BookedMeeting>> ListBookedOverlapsAsync(string emailKey, MeetingSlot requestedSlot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(requestedSlot);

        // A row with no event or no consultant cannot be looked up, so it keeps refusing.
        var rows = await scopes.RunAsBackendAsync(
            database => database.MeetingBookings
                .AsNoTracking()
                .Where(Overlapping(requestedSlot.StartsAt.UtcDateTime, requestedSlot.EndsAt.UtcDateTime))
                .Where(row => row.EmailKey == emailKey && row.Status == Booked && row.ConsultantId != null && row.CalendarEventId != null)
                .Select(row => new { row.Id, row.StartsAt, row.ConsultantId, row.CalendarEventId })
                .ToListAsync(cancellationToken),
            LogReadFailed,
            ReadFailed,
            cancellationToken);

        // The filter matched on the consultant and the event, so the row has both.
        return [.. rows.Select(row => new BookedMeeting(row.Id, InZone(row.StartsAt), row.ConsultantId!.Value, row.CalendarEventId!))];
    }

    /// <inheritdoc/>
    public Task CancelAsync(Guid attemptId, CancellationToken cancellationToken) =>
        scopes.RunAsBackendAsync(
            database => database.MeetingBookings
                .Where(row => row.Id == attemptId && row.Status == Booked)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.Status, Cancelled), cancellationToken),
            LogStoreFailed,
            StoreFailed,
            cancellationToken);

    /// <inheritdoc/>
    public async Task SettleAsync(
        Guid attemptId,
        MeetingBookingAttempt attempt,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(attempt);

        var status = MeetingBookingStatusText.Of(attempt.Status);
        var httpStatus = (short?)attempt.HttpStatus;
        var calendarEventId = attempt.Booking?.CalendarEventId;
        var resolvedAt = clock.GetUtcNow().UtcDateTime;
        var keptUntil = expiresAt.UtcDateTime;

        await scopes.RunAsBackendAsync(
            database => database.MeetingBookings
                .Where(row => row.Id == attemptId)
                .ExecuteUpdateAsync(
                    set => set
                        .SetProperty(row => row.Status, status)
                        .SetProperty(row => row.LeaseExpiresAt, (DateTime?)null)
                        .SetProperty(row => row.ResolvedAt, resolvedAt)
                        .SetProperty(row => row.HttpStatus, httpStatus)
                        .SetProperty(row => row.CalendarEventId, calendarEventId)
                        .SetProperty(row => row.ExpiresAt, keptUntil),
                    cancellationToken),
            LogStoreFailed,
            StoreFailed,
            cancellationToken);
    }

    // False where another attempt of the person's is pending, so this one is stored blocked instead.
    private static async Task<bool> TryInsertPendingAsync(
        PlatformDbContext database,
        PendingMeetingBooking pendingAttempt,
        DateTime now,
        CancellationToken cancellationToken)
    {
        await database.MeetingBookings.Where(row => row.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);

        // Past its lease a pending attempt has stalled or crashed, so whether it booked is unknown.
        await ResolveAsync(
            database.MeetingBookings.Where(row =>
                row.EmailKey == pendingAttempt.EmailKey && row.Status == Pending && row.LeaseExpiresAt <= now),
            Unknown,
            now,
            cancellationToken);

        if (await InsertUnlessPendingAsync(database, pendingAttempt, cancellationToken) == 1)
        {
            return true;
        }

        database.MeetingBookings.Add(BlockedRow(pendingAttempt, now));
        await database.SaveChangesAsync(cancellationToken);

        return false;
    }

    private static async Task<MeetingConsultantChoice> ReserveOrBlockAsync(
        PlatformDbContext database,
        PendingMeetingBooking pendingAttempt,
        MeetingSlot requestedSlot,
        IReadOnlyList<MeetingConsultant> candidates,
        DateTime readStartedAt,
        DateTime keptUntil,
        DateTime now,
        CancellationToken cancellationToken)
    {
        // Held to the commit, so the next reservation reads the consultant this one takes.
        await database.Database.ExecuteSqlAsync($"select pg_advisory_xact_lock({ReservationLock})", cancellationToken);

        // Locks the attempt's row, so an attempt taking over its lease waits for this one and sees its end.
        // A row already taken over is unknown, so it overlaps its own end and is refused.
        var attemptRow = database.MeetingBookings.Where(row => row.Id == pendingAttempt.Id);
        var endsAt = requestedSlot.EndsAt.UtcDateTime;
        await attemptRow.ExecuteUpdateAsync(set => set.SetProperty(row => row.EndsAt, endsAt), cancellationToken);

        var choice = await BlockedByOverlapAsync(database, pendingAttempt.EmailKey, requestedSlot, cancellationToken)
            ?? await FreeCandidateAsync(database, candidates, requestedSlot, readStartedAt, cancellationToken);

        // Kept as an unknown one would be, since a crash before the settle leaves it to become one.
        await (choice.Consultant is { } consultant
            ? attemptRow.ExecuteUpdateAsync(
                set => set.SetProperty(row => row.ExpiresAt, keptUntil).SetProperty(row => row.ConsultantId, consultant.Id),
                cancellationToken)
            : ResolveAsync(attemptRow, Blocked, now, cancellationToken));

        return choice;
    }

    // An unknown row keeps its consultant, so they stay taken while it may exist.
    private static async Task<MeetingConsultantChoice> FreeCandidateAsync(
        PlatformDbContext database,
        IReadOnlyList<MeetingConsultant> candidates,
        MeetingSlot requestedSlot,
        DateTime readStartedAt,
        CancellationToken cancellationToken)
    {
        List<Guid?> candidateIds = [.. candidates.Select(candidate => (Guid?)candidate.Id)];

        var takenIds = await database.MeetingBookings
            .Where(HoldsBeyondRead(readStartedAt))
            .Where(Overlapping(requestedSlot.StartsAt.UtcDateTime, requestedSlot.EndsAt.UtcDateTime))
            .Where(row => candidateIds.Contains(row.ConsultantId))
            .Select(row => row.ConsultantId)
            .ToListAsync(cancellationToken);

        return candidates.FirstOrDefault(candidate => !takenIds.Contains(candidate.Id)) is { } free
            ? MeetingConsultantChoice.Chosen(free)
            : MeetingConsultantChoice.NoneFree;
    }

    // Running or unconfirmed, or booked too late for the calendar read to show; an older booking is left to that read.
    // The margin goes on the column: taken off the stub's read start, the earliest instant there is, it would throw.
    private static Expression<Func<Entities.MeetingBooking, bool>> HoldsBeyondRead(DateTime readStartedAt) =>
        row => row.Status == Pending || row.Status == Unknown || (row.Status == Booked && row.ResolvedAt + ReadMargin > readStartedAt);

    // Half-open, so a meeting may start as another ends. A row with no end was never reserved, so it overlaps nothing.
    private static Expression<Func<Entities.MeetingBooking, bool>> Overlapping(DateTime startsAt, DateTime endsAt) =>
        row => row.StartsAt < endsAt && startsAt < row.EndsAt;

    private static Task<int> ResolveAsync(
        IQueryable<Entities.MeetingBooking> rows,
        string status,
        DateTime now,
        CancellationToken cancellationToken) =>
        rows.ExecuteUpdateAsync(
            set => set
                .SetProperty(row => row.Status, status)
                .SetProperty(row => row.LeaseExpiresAt, (DateTime?)null)
                .SetProperty(row => row.ResolvedAt, now),
            cancellationToken);

    private static async Task<MeetingConsultantChoice?> BlockedByOverlapAsync(
        PlatformDbContext database,
        string emailKey,
        MeetingSlot requestedSlot,
        CancellationToken cancellationToken)
    {
        var startsAt = requestedSlot.StartsAt.UtcDateTime;

        var overlappingRow = await database.MeetingBookings
            .AsNoTracking()
            .Where(Overlapping(startsAt, requestedSlot.EndsAt.UtcDateTime))
            .Where(row => row.EmailKey == emailKey && OpenStatuses.Contains(row.Status))
            // A booked meeting at the same start answers a retry, whichever overlapping row Postgres reads first.
            .OrderByDescending(row => row.Status == Booked && row.StartsAt == startsAt)
            .FirstOrDefaultAsync(cancellationToken);

        // The overlap matched on the end, so the row has one.
        return overlappingRow is null
            ? null
            : MeetingConsultantChoice.BlockedBy(new OpenMeetingBooking(
                overlappingRow.Status == Booked ? MeetingBookingStatus.Booked : MeetingBookingStatus.Unknown,
                new MeetingSlot(InZone(overlappingRow.StartsAt), InZone(overlappingRow.EndsAt!.Value)),
                overlappingRow.ConsultantId));
    }

    // On conflict rather than a mapped 23505, which would abort the transaction the blocked row is written in.
    private static Task<int> InsertUnlessPendingAsync(
        PlatformDbContext database,
        PendingMeetingBooking pendingAttempt,
        CancellationToken cancellationToken)
    {
        var startsAt = pendingAttempt.StartsAt.UtcDateTime;
        var leaseExpiresAt = pendingAttempt.LeaseExpiresAt.UtcDateTime;
        var expiresAt = pendingAttempt.ExpiresAt.UtcDateTime;

        return database.Database.ExecuteSqlAsync(
            $"""
            insert into platform.meeting_booking (id, email_key, starts_at, status, lease_expires_at, expires_at)
            values ({pendingAttempt.Id}, {pendingAttempt.EmailKey}, {startsAt}, {Pending}, {leaseExpiresAt}, {expiresAt})
            on conflict do nothing
            """,
            cancellationToken);
    }

    private static Entities.MeetingBooking BlockedRow(PendingMeetingBooking pendingAttempt, DateTime now) =>
        new()
        {
            Id = pendingAttempt.Id,
            EmailKey = pendingAttempt.EmailKey,
            StartsAt = pendingAttempt.StartsAt.UtcDateTime,
            Status = Blocked,
            ResolvedAt = now,
            ExpiresAt = pendingAttempt.ExpiresAt.UtcDateTime,
        };

    private static DateTimeOffset InZone(DateTime utc) => MeetingCalendar.InZone(new DateTimeOffset(utc, TimeSpan.Zero));

    // ErrorCode, not Code: the Sentry scrubber drops a `code` key as an OTP code.
    [LoggerMessage(
        EventId = 81,
        Level = LogLevel.Error,
        Message = "A meeting booking attempt write was refused {ErrorCode} {DbMessage} {Hint}")]
    private partial void LogStoreFailed(string? errorCode, string dbMessage, string? hint);

    [LoggerMessage(
        EventId = 86,
        Level = LogLevel.Error,
        Message = "The meeting booking attempts could not be read {ErrorCode} {DbMessage} {Hint}")]
    private partial void LogReadFailed(string? errorCode, string dbMessage, string? hint);
}
