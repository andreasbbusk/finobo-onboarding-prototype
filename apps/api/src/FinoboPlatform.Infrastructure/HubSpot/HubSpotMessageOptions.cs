namespace FinoboPlatform.Infrastructure.HubSpot;

/// <summary>What <see cref="HubSpotTransport"/> attaches to each message for the handlers below it.</summary>
internal static class HubSpotMessageOptions
{
    private static readonly HttpRequestOptionsKey<string> OperationKey = new("HubSpot.Operation");

    private static readonly HttpRequestOptionsKey<bool> ReplayableKey = new("HubSpot.Replayable");

    /// <summary>Marks <paramref name="message"/> with what <paramref name="request"/> says about itself.</summary>
    internal static void Attach(HttpRequestMessage message, HubSpotRequest request)
    {
        message.Options.Set(OperationKey, request.Operation);
        message.Options.Set(ReplayableKey, request.IsReplayable);
    }

    /// <summary>The call's identifier-free name, for a log line that may not carry its path.</summary>
    internal static string OperationOf(HttpRequestMessage message) =>
        message.Options.TryGetValue(OperationKey, out var operation) ? operation : "unnamed";

    /// <summary>Whether the call changes nothing, so the pipeline may send it twice.</summary>
    // Unmarked counts as unsafe: a message that reached the pipeline some other way is not retried.
    internal static bool IsReplayable(HttpRequestMessage? message) =>
        message is not null
        && message.Options.TryGetValue(ReplayableKey, out var replayable)
        && replayable;
}
