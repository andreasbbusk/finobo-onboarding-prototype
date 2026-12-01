using FinoboPlatform.Core.Telemetry.Interfaces;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>
/// The analytics port, keeping what it was told: the lead events on <c>POST /otp/verify</c> have no
/// other observable effect.
/// </summary>
internal sealed class RecordingAnalyticsClient : IAnalyticsClient
{
    private readonly List<CapturedEvent> _captured = [];

    /// <summary>Every event captured, in order.</summary>
    internal IReadOnlyList<CapturedEvent> Captured => _captured;

    /// <summary>
    /// Thrown after recording, which makes the catch in <c>POST /onboarding/economic-check</c>
    /// reachable: a capture must never throw into a handler.
    /// </summary>
    internal Exception? Failure { get; set; }

    public void Capture(
        string distinctId,
        string eventName,
        IReadOnlyDictionary<string, object>? properties = null)
    {
        _captured.Add(new CapturedEvent(distinctId, eventName, properties));

        if (Failure is not null)
        {
            throw Failure;
        }
    }
}
