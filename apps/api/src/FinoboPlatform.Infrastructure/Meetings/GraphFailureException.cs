using System.Globalization;
using System.Net;
using Microsoft.Graph.Models.ODataErrors;
using Microsoft.Kiota.Abstractions;

namespace FinoboPlatform.Infrastructure.Meetings;

/// <summary>The cause of a Graph 502 or 504; never thrown alone.</summary>
// A refusal carries Graph's message, though it can name a user and their object id, since its status and code alone hide what failed.
public sealed class GraphFailureException : Exception
{
    private GraphFailureException(string message, Exception? failure = null)
        : base(message, failure)
    {
    }

    /// <summary>Graph's status, error code and message, after the <paramref name="statuses"/> it answered.</summary>
    internal static GraphFailureException Refused(ApiException refused, IReadOnlyList<HttpStatusCode> statuses) =>
        new(string.Create(
            CultureInfo.InvariantCulture,
            $"Graph failed with status {refused.ResponseStatusCode} and code {(refused as ODataError)?.Error?.Code}{Saying(refused)}{InTurn(statuses)}"));

    /// <summary>A call that ended in <paramref name="failure"/> before Graph's last answer, after the <paramref name="statuses"/> it answered.</summary>
    internal static GraphFailureException Unfinished(Exception failure, IReadOnlyList<HttpStatusCode> statuses) =>
        new($"The call to Graph did not finish{InTurn(statuses)}", failure);

    /// <summary>A group that answered, though none of its <paramref name="memberCount"/> members has a mail.</summary>
    internal static GraphFailureException NoBookableMember(int memberCount) =>
        new(string.Create(CultureInfo.InvariantCulture, $"The consultant group answered {memberCount} members and none has a mail"));

    /// <summary>A free/busy none of whose <paramref name="entryCount"/> entries is a consultant's without an error, or that answered none.</summary>
    internal static GraphFailureException NoCalendarAnswered(int entryCount) =>
        new(string.Create(CultureInfo.InvariantCulture, $"The free/busy answered no consultant's calendar without an error, of {entryCount} entries"));

    /// <summary>A photo Graph answered without an image, the last of the <paramref name="statuses"/> it answered.</summary>
    internal static GraphFailureException NoImage(IReadOnlyList<HttpStatusCode> statuses) =>
        new($"Graph answered the photo without an image{InTurn(statuses)}");

    /// <summary>An event Graph answered without a UTC start, the last of the <paramref name="statuses"/> it answered.</summary>
    internal static GraphFailureException NoEventStart(IReadOnlyList<HttpStatusCode> statuses) =>
        new($"Graph answered the event without a start in UTC{InTurn(statuses)}");

    /// <summary>A creation Graph answered without the event's id.</summary>
    internal static GraphFailureException NoEventId() => new("Graph answered the meeting's creation without an event id");

    /// <summary>A body the SDK could not parse, named only by what the SDK threw, since its message can quote the body.</summary>
    internal static GraphFailureException Unparsable(Exception failure, IReadOnlyList<HttpStatusCode> statuses) =>
        new($"Graph answered a body the SDK could not parse: {failure.GetType().Name}{InTurn(statuses)}");

    /// <summary>Graph's own message on <paramref name="refused"/>; null where the SDK threw without an OData error.</summary>
    // The SDK's own text, as for spent resends, quotes the raw body, which can be a gateway's page, so only an OData error's message is read.
    internal static string? GraphMessage(ApiException refused) => (refused as ODataError)?.Error?.Message;

    private static string Saying(ApiException refused) =>
        GraphMessage(refused) is { } message ? $", saying \"{message}\"" : string.Empty;

    // Every status, so a 429 or 5xx that a deadline or a later answer cut short still shows.
    private static string InTurn(IReadOnlyList<HttpStatusCode> statuses) =>
        statuses.Count == 0 ? string.Empty : $"; Graph answered {string.Join(", ", statuses.Select(status => (int)status))}";
}
