using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.HubSpotUpload.Writes;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.HubSpotUpload.HubSpot;

/// <summary>A meeting's HubSpot owner from <c>platform.finobo_consultant</c>, or the outcome that settles the write without one.</summary>
internal sealed partial class ConsultantOwnerLookup(
    IFinoboConsultantRepository consultants,
    IIssueReporter issues,
    ILogger<ConsultantOwnerLookup> logger)
{
    /// <summary>Raised when the consultant has no row or no owner id in it.</summary>
    internal const string NotAnOwnerIssue = "A customer consultant has no HubSpot owner id in the consultant table, so their meeting is not written";

    /// <summary>Raised when a meeting's write lacks the consultant's id, so there is nothing to look the owner up by.</summary>
    internal const string MissingConsultantIssue = "A booked meeting's write names no consultant to own it, so it is not written";

    /// <summary>Raised when the table could not be read.</summary>
    internal const string LookupFailedIssue = "A customer consultant's HubSpot owner could not be read, so the meeting is not written yet";

    /// <summary>The table read's name in dead letters.</summary>
    private const string ReadOperation = "consultants.read";

    /// <summary>A row read without an owner id, by its name in dead letters.</summary>
    private const string OwnerOperation = "consultants.owner";

    /// <summary>The owner id of <paramref name="meeting"/>'s consultant, or else the outcome that settles the write.</summary>
    internal async Task<(string? OwnerId, UploadOutcome? Failure)> OwnerIdAsync(MeetingWrite meeting, CancellationToken cancellationToken)
    {
        if (meeting.ConsultantId is not { } consultantId)
        {
            return (null, NoOwner(MissingConsultantIssue, null, UploadOutcome.Unreadable));
        }

        string? ownerId;
        try
        {
            ownerId = await consultants.FindOwnerIdAsync(consultantId, cancellationToken);
        }
        catch (InternalErrorException failure)
        {
            return (null, LookupFailed(new UploadOutcome(UploadOutcome.Verdict.Transient, ReadOperation), failure));
        }

        // Rejected rather than retried: the sync fills the id once a day, after this write's last delivery.
        return ownerId is null
            ? (null, NoOwner(NotAnOwnerIssue, consultantId, new UploadOutcome(UploadOutcome.Verdict.Rejected, OwnerOperation)))
            : (ownerId, null);
    }

    /// <summary>Raises <paramref name="issue"/> for a meeting with no owner to write it with, and hands back <paramref name="outcome"/>.</summary>
    private UploadOutcome NoOwner(string issue, Guid? consultantId, UploadOutcome outcome)
    {
        LogNoOwner(issue);
        issues.CaptureError(issue, new Dictionary<string, object?>(StringComparer.Ordinal) { ["consultantId"] = consultantId });

        return outcome;
    }

    /// <summary>Raises the lookup-failed issue for <paramref name="failure"/>, and hands back <paramref name="outcome"/>.</summary>
    // The type only: a database message can carry the row.
    private UploadOutcome LookupFailed(UploadOutcome outcome, Exception failure)
    {
        LogLookupFailed(failure.GetType().Name);
        issues.CaptureError(
            LookupFailedIssue,
            new Dictionary<string, object?>(StringComparer.Ordinal) { ["exceptionType"] = failure.GetType().Name });

        return outcome;
    }

    /// <summary>Logs that a meeting has no owner, with the issue's text as the reason.</summary>
    // The issue's own constant text and no identifier: a log line reaches Sentry as an unscrubbed breadcrumb.
    [LoggerMessage(EventId = 102, Level = LogLevel.Warning, Message = "A booked meeting has no HubSpot owner {Reason}")]
    private partial void LogNoOwner(string reason);

    /// <summary>Logs a table read that failed, with the exception type only.</summary>
    [LoggerMessage(
        EventId = 103,
        Level = LogLevel.Warning,
        Message = "A customer consultant's HubSpot owner could not be read {ExceptionType}")]
    private partial void LogLookupFailed(string exceptionType);
}
