using FinoboPlatform.Infrastructure.HubSpot;

namespace FinoboPlatform.HubSpotUpload.HubSpot;

/// <summary>What became of one queued write, with only the identifier-free detail a log line may carry.</summary>
/// <param name="Operation">The call it ended on, such as <c>contacts.search</c>.</param>
/// <param name="Status">The status HubSpot answered a failed call with, where it answered.</param>
/// <param name="Category">HubSpot's error category, where it sent one.</param>
internal sealed record UploadOutcome(UploadOutcome.Verdict Ruling, string Operation, int? Status = null, string? Category = null)
{
    /// <summary>A message whose body holds no write.</summary>
    internal static readonly UploadOutcome Unreadable = new(Verdict.Rejected, "message.read");

    /// <summary>Whether the write reached HubSpot, and if not, whether a later delivery can.</summary>
    internal enum Verdict
    {
        /// <summary>HubSpot holds the write.</summary>
        Delivered,

        /// <summary>The write did not reach HubSpot this time; a later delivery may.</summary>
        Transient,

        /// <summary>No delivery of this write can reach HubSpot.</summary>
        Rejected,
    }

    /// <summary>The write reached HubSpot through <paramref name="operation"/>.</summary>
    internal static UploadOutcome Delivered(string operation) => new(Verdict.Delivered, operation);

    /// <summary>The write ended on <paramref name="operation"/> with <paramref name="failure"/>.</summary>
    // Only a 400 is permanent: search lag's 409, a 429, a 5xx, a timeout, a 401 or 403 and the portal guard can all clear.
    internal static UploadOutcome Failed(string operation, HubSpotException failure) =>
        new(
            failure is { Kind: HubSpotFailureKind.Http, Status: 400 } ? Verdict.Rejected : Verdict.Transient,
            operation,
            failure.Status,
            failure.Category);
}
