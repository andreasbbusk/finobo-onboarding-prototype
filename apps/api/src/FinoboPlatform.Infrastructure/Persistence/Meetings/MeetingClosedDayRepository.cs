using FinoboPlatform.Core.Modules.Meetings.Interfaces;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Persistence.Meetings;

/// <summary><c>platform.meeting_closed_day</c>, read in a backend scope.</summary>
internal sealed partial class MeetingClosedDayRepository(
    PlatformScopeFactory scopes,
    ILogger<MeetingClosedDayRepository> logger) : IMeetingClosedDayRepository
{
    private const string ReadFailed = "The closed days could not be read";

    /// <inheritdoc/>
    public async Task<IReadOnlySet<DateOnly>> ListClosedDaysAsync(DateOnly first, DateOnly last, CancellationToken cancellationToken) =>
        await scopes.RunAsBackendAsync(
            async database => (await database.MeetingClosedDays
                .Where(row => row.Day >= first && row.Day <= last)
                .Select(row => row.Day)
                .ToListAsync(cancellationToken)).ToHashSet(),
            LogReadFailed,
            ReadFailed,
            cancellationToken);

    // ErrorCode, not Code: the Sentry scrubber drops a `code` key as an OTP code.
    [LoggerMessage(
        EventId = 85,
        Level = LogLevel.Error,
        Message = "The meeting closed days could not be read {ErrorCode} {DbMessage} {Hint}")]
    private partial void LogReadFailed(string? errorCode, string dbMessage, string? hint);
}
