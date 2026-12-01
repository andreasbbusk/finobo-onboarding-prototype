namespace FinoboPlatform.Core.Telemetry.Interfaces;

/// <summary>
/// Raises an operator-visible issue for a failure the caller is never told about. Best-effort: an
/// unreachable tracker never fails an onboarding. See <c>docs/api/shared/telemetry/sentry/issues.md</c>.
/// </summary>
public interface IIssueReporter
{
    /// <summary>An anomaly worth investigating that the request survived.</summary>
    /// <param name="message">The issue's title. A constant, never caller-supplied text.</param>
    /// <param name="context">Extra fields to carry with it. Redacted on the way out; keep personal data out.</param>
    void CaptureWarning(string message, IReadOnlyDictionary<string, object?>? context = null);

    /// <summary>A failure the request could not repair and did not report to the caller.</summary>
    /// <param name="message">The issue's title. A constant, never caller-supplied text.</param>
    /// <param name="context">Extra fields to carry with it. Redacted on the way out; keep personal data out.</param>
    void CaptureError(string message, IReadOnlyDictionary<string, object?>? context = null);
}
