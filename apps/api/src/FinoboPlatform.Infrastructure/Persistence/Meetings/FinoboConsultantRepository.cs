using FinoboPlatform.Core.Modules.Meetings;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Persistence.Meetings;

/// <summary><c>platform.finobo_consultant</c>, each call in its own backend scope.</summary>
internal sealed partial class FinoboConsultantRepository(
    PlatformScopeFactory scopes,
    ILogger<FinoboConsultantRepository> logger) : IFinoboConsultantRepository
{
    /// <summary>The message of the exception a failed read throws.</summary>
    private const string ReadFailed = "The consultant could not be read";

    /// <summary>The message of the exception a failed save throws.</summary>
    private const string SaveFailed = "The consultant could not be saved";

    /// <summary>The message of the exception a failed read of the dates throws.</summary>
    private const string DatesReadFailed = "The consultants' dates could not be read";

    /// <inheritdoc/>
    public async Task<string?> FindOwnerIdAsync(Guid id, CancellationToken cancellationToken) =>
        ValueOf(await scopes.RunAsBackendAsync(
            database => database.FinoboConsultants.Where(row => row.Id == id).Select(row => row.HubspotOwnerId).FirstOrDefaultAsync(cancellationToken),
            LogReadFailed,
            ReadFailed,
            cancellationToken));

    /// <inheritdoc/>
    public async Task<MeetingConsultant?> FindConsultantAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await scopes.RunAsBackendAsync(
            database => database.FinoboConsultants
                .AsNoTracking()
                .Where(row => row.Id == id)
                .Select(row => new { row.FirstName, row.Photo })
                .FirstOrDefaultAsync(cancellationToken),
            LogReadFailed,
            ReadFailed,
            cancellationToken);

        return row is not null && ValueOf(row.FirstName) is { } firstName ? new MeetingConsultant(id, firstName, Photo: row.Photo) : null;
    }

    /// <inheritdoc/>
    // One statement, so the mail comparison and the owner id it clears cannot interleave with another write.
    // HubSpot matches a mail regardless of case, so a change of case keeps the id.
    public async Task<string?> SaveMemberAsync(MeetingConsultant member, DateOnly? activeFrom, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(member);

        var ownerIds = await scopes.RunAsBackendAsync(
            database => database.Database.SqlQuery<string?>(
                $"""
                insert into platform.finobo_consultant (id, email, first_name, last_name, active_from)
                values ({member.Id}, {member.Email}, nullif({member.FirstName}, ''), nullif({member.LastName}, ''), {activeFrom})
                on conflict (id) do update
                   set email            = excluded.email,
                       first_name       = excluded.first_name,
                       last_name        = excluded.last_name,
                       hubspot_owner_id = case when lower(finobo_consultant.email) = lower(excluded.email) then finobo_consultant.hubspot_owner_id end,
                       -- never on or after an end a person set, which the dates check refuses
                       active_from      = coalesce(
                                            finobo_consultant.active_from,
                                            case when finobo_consultant.inactive_from is null or finobo_consultant.inactive_from > excluded.active_from
                                                 then excluded.active_from end)
                returning hubspot_owner_id as "Value"
                """).ToListAsync(cancellationToken),
            LogSaveFailed,
            SaveFailed,
            cancellationToken);

        return ValueOf(ownerIds.Single());
    }

    /// <inheritdoc/>
    public Task SaveOwnerIdAsync(Guid id, string ownerId, CancellationToken cancellationToken) =>
        scopes.RunAsBackendAsync(
            database => database.FinoboConsultants
                .Where(row => row.Id == id)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.HubspotOwnerId, ownerId), cancellationToken),
            LogOwnerIdSaveFailed,
            SaveFailed,
            cancellationToken);

    /// <inheritdoc/>
    // EF translates != with C#'s null semantics, so a photo replacing none, and none replacing a photo, both write.
    public Task SavePhotoAsync(Guid id, string? photo, CancellationToken cancellationToken) =>
        scopes.RunAsBackendAsync(
            database => database.FinoboConsultants
                .Where(row => row.Id == id && row.Photo != photo)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.Photo, photo), cancellationToken),
            LogPhotoSaveFailed,
            SaveFailed,
            cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<MeetingConsultantDates>> ListBookableDatesAsync(IReadOnlyCollection<Guid> consultantIds, CancellationToken cancellationToken)
    {
        List<Guid> ids = [.. consultantIds];

        var rows = await scopes.RunAsBackendAsync(
            database => database.FinoboConsultants
                .AsNoTracking()
                .Where(row => ids.Contains(row.Id))
                .Select(row => new { row.Id, row.FirstName, row.LastName, row.HubspotOwnerId, row.ActiveFrom, row.InactiveFrom })
                .ToListAsync(cancellationToken),
            LogDatesReadFailed,
            DatesReadFailed,
            cancellationToken);

        // The upload writes a booked meeting with the owner id, so a consultant without one is never offered.
        return [.. rows
            .Where(row => ValueOf(row.FirstName) is not null && ValueOf(row.LastName) is not null && ValueOf(row.HubspotOwnerId) is not null && row.ActiveFrom is not null)
            .Select(row => new MeetingConsultantDates(row.Id, row.ActiveFrom!.Value, row.InactiveFrom))];
    }

    // A blank column is no value, so one a person cleared with '' reads as one cleared with null.
    private static string? ValueOf(string? column) => string.IsNullOrWhiteSpace(column) ? null : column;

    /// <summary>Logs a failed read with Postgres' error code, message and hint.</summary>
    // ErrorCode, not Code: the Sentry scrubber drops a `code` key as an OTP code.
    [LoggerMessage(
        EventId = 100,
        Level = LogLevel.Error,
        Message = "A consultant could not be read {ErrorCode} {DbMessage} {Hint}")]
    private partial void LogReadFailed(string? errorCode, string dbMessage, string? hint);

    /// <summary>Logs a failed save with Postgres' error code, message and hint.</summary>
    [LoggerMessage(
        EventId = 101,
        Level = LogLevel.Error,
        Message = "A consultant could not be saved {ErrorCode} {DbMessage} {Hint}")]
    private partial void LogSaveFailed(string? errorCode, string dbMessage, string? hint);

    /// <summary>Logs a failed owner id save with Postgres' error code, message and hint.</summary>
    [LoggerMessage(
        EventId = 105,
        Level = LogLevel.Error,
        Message = "A consultant's HubSpot owner id could not be saved {ErrorCode} {DbMessage} {Hint}")]
    private partial void LogOwnerIdSaveFailed(string? errorCode, string dbMessage, string? hint);

    /// <summary>Logs a failed photo save with Postgres' error code, message and hint.</summary>
    [LoggerMessage(
        EventId = 109,
        Level = LogLevel.Error,
        Message = "A consultant's photo could not be saved {ErrorCode} {DbMessage} {Hint}")]
    private partial void LogPhotoSaveFailed(string? errorCode, string dbMessage, string? hint);

    /// <summary>Logs a failed read of the consultants' dates with Postgres' error code, message and hint.</summary>
    [LoggerMessage(
        EventId = 108,
        Level = LogLevel.Error,
        Message = "The consultants' dates could not be read {ErrorCode} {DbMessage} {Hint}")]
    private partial void LogDatesReadFailed(string? errorCode, string dbMessage, string? hint);
}
