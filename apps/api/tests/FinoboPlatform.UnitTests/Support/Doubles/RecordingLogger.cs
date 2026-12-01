using Microsoft.Extensions.Logging;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>An <see cref="ILogger"/> that keeps each line's fields and rendered text, so a test can assert on both.</summary>
internal class RecordingLogger : ILogger
{
    private readonly Lock _gate = new();

    private readonly List<RecordedLog> _entries = [];

    /// <summary>Every line it was asked to write, in order.</summary>
    internal IReadOnlyList<RecordedLog> Entries => _entries;

    /// <summary>Scopes are not recorded.</summary>
    /// <returns>Always <see langword="null"/>.</returns>
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    /// <summary>Every level is enabled, so nothing is filtered before it is recorded.</summary>
    public bool IsEnabled(LogLevel logLevel) => true;

    /// <summary>Records the rendered message, the exception, and, where the state is structured, its fields.</summary>
    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        ArgumentNullException.ThrowIfNull(formatter);

        var fields = state is IReadOnlyList<KeyValuePair<string, object?>> structured
            ? structured.ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal)
            : [];

        // A subject may log from parallel tasks.
        lock (_gate)
        {
            _entries.Add(new RecordedLog(logLevel, formatter(state, exception), fields) { Exception = exception });
        }
    }
}

/// <summary>The same recorder for a collaborator that asks for <see cref="ILogger{T}"/>.</summary>
internal sealed class RecordingLogger<T> : RecordingLogger, ILogger<T>;
