using FinoboPlatform.Core.Telemetry.Interfaces;

namespace FinoboPlatform.Infrastructure.Telemetry.Sentry;

/// <summary>The issue reporter over the Sentry hub. See <c>docs/api/shared/telemetry/sentry/issues.md</c>.</summary>
internal sealed class SentryIssueReporter(IHub hub) : IIssueReporter
{
    /// <summary>Reports a warning-level message.</summary>
    public void CaptureWarning(string message, IReadOnlyDictionary<string, object?>? context = null) =>
        Capture(message, SentryLevel.Warning, context);

    /// <summary>Reports an error-level message.</summary>
    public void CaptureError(string message, IReadOnlyDictionary<string, object?>? context = null) =>
        Capture(message, SentryLevel.Error, context);

    // Per capture, not on the ambient scope, which would leak these extras into later events of the request.
    private void Capture(string message, SentryLevel level, IReadOnlyDictionary<string, object?>? context) =>
        hub.CaptureMessage(message, scope => Describe(scope, message, context), level);

    private static void Describe(Scope scope, string message, IReadOnlyDictionary<string, object?>? context)
    {
        // Grouped by the constant title, not the attached stack, which differs between call paths to one problem.
        scope.SetFingerprint(message);

        if (context is null)
        {
            return;
        }

        foreach (var (name, value) in context)
        {
            scope.SetExtra(name, value);
        }
    }
}
