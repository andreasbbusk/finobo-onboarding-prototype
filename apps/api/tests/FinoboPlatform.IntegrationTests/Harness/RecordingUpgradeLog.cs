using System.Globalization;
using DbUp.Engine.Output;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>Keeps what the runner logged, so a test whose subject is a reported line can read it.</summary>
internal sealed class RecordingUpgradeLog : IUpgradeLog
{
    private readonly List<string> _lines = [];

    /// <summary>Every line, formatted as the runner formatted it.</summary>
    internal IReadOnlyList<string> Lines => _lines;

    /// <inheritdoc/>
    public void LogTrace(string format, params object[] args) => Record(format, args);

    /// <inheritdoc/>
    public void LogDebug(string format, params object[] args) => Record(format, args);

    /// <inheritdoc/>
    public void LogInformation(string format, params object[] args) => Record(format, args);

    /// <inheritdoc/>
    public void LogWarning(string format, params object[] args) => Record(format, args);

    /// <inheritdoc/>
    public void LogError(string format, params object[] args) => Record(format, args);

    /// <inheritdoc/>
    public void LogError(Exception ex, string format, params object[] args) => Record(format, args);

    // Formatted as DbUp's console log does, so a test reads the line an operator would.
    private void Record(string format, params object[] args) =>
        _lines.Add(args.Length == 0
            ? format
            : string.Format(CultureInfo.InvariantCulture, format, args));
}
