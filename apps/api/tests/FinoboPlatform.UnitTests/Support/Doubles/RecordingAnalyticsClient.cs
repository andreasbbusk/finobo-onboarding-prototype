using FinoboPlatform.Core.Telemetry.Interfaces;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>The analytics port, keeping what it was told.</summary>
internal sealed class RecordingAnalyticsClient : IAnalyticsClient
{
    private readonly List<CapturedEvent> _captured = [];

    /// <summary>Every event it was asked to capture, in order.</summary>
    internal IReadOnlyList<CapturedEvent> Captured => _captured;

    /// <summary>Records the event instead of sending it.</summary>
    public void Capture(
        string distinctId,
        string eventName,
        IReadOnlyDictionary<string, object>? properties = null) =>
        _captured.Add(new CapturedEvent(distinctId, eventName, properties));
}
