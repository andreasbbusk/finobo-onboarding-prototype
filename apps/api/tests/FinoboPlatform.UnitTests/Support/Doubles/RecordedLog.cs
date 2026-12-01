using Microsoft.Extensions.Logging;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>One recorded log entry.</summary>
internal sealed record RecordedLog(LogLevel Level, string Message, IReadOnlyDictionary<string, object?> Fields)
{
    /// <summary>The exception the line was written with, which the rendered message leaves out.</summary>
    internal Exception? Exception { get; init; }
}
