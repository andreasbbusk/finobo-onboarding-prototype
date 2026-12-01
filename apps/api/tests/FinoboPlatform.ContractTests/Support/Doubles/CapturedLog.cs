using Microsoft.Extensions.Logging;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>One recorded log entry.</summary>
/// <param name="Exception">The exception attached to the entry, which a console writes out beside the message.</param>
internal sealed record CapturedLog(
    string Category,
    LogLevel Level,
    string Message,
    IReadOnlyDictionary<string, object?> Fields,
    Exception? Exception = null);
