using FinoboPlatform.Core.Telemetry.Interfaces;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>
/// The issue-reporting port, keeping what it was told: the calculator's absorbed persist failure
/// answers 200 either way, so only this tells a reported failure from a swallowed one.
/// </summary>
internal sealed class RecordingIssueReporter : IIssueReporter
{
    private readonly List<CapturedIssue> _captured = [];

    /// <summary>Everything it was asked to raise, in order.</summary>
    internal IReadOnlyList<CapturedIssue> Captured => _captured;

    /// <summary>Records a warning instead of raising one.</summary>
    public void CaptureWarning(string message, IReadOnlyDictionary<string, object?>? context = null) =>
        _captured.Add(new CapturedIssue(IsError: false, message, context));

    /// <summary>Records an error instead of raising one.</summary>
    public void CaptureError(string message, IReadOnlyDictionary<string, object?>? context = null) =>
        _captured.Add(new CapturedIssue(IsError: true, message, context));

    /// <summary>One captured issue.</summary>
    /// <param name="IsError">Which of the two methods was called.</param>
    /// <param name="Message">The issue's title.</param>
    /// <param name="Context">What travelled with it.</param>
    internal sealed record CapturedIssue(
        bool IsError,
        string Message,
        IReadOnlyDictionary<string, object?>? Context);
}
