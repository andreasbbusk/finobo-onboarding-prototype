using FinoboPlatform.Core.Telemetry.Interfaces;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>
/// The issue-reporting port, keeping what it was told: a failed compensating delete is observable
/// nowhere else.
/// </summary>
internal sealed class RecordingIssueReporter : IIssueReporter
{
    private readonly List<CapturedIssue> _captured = [];

    /// <summary>Every issue reported, in order.</summary>
    internal IReadOnlyList<CapturedIssue> Captured => _captured;

    /// <summary>Thrown by an error capture instead of recording it, where set.</summary>
    internal Exception? Failure { get; set; }

    public void CaptureWarning(string message, IReadOnlyDictionary<string, object?>? context = null) =>
        _captured.Add(new CapturedIssue(IssueLevel.Warning, message, context));

    public void CaptureError(string message, IReadOnlyDictionary<string, object?>? context = null) =>
        _captured.Add(Failure is { } failure ? throw failure : new CapturedIssue(IssueLevel.Error, message, context));
}
