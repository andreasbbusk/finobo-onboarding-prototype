using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>
/// Records log entries in memory, at the provider rather than off <c>Console.Out</c>, which every
/// parallel test shares.
/// </summary>
internal sealed class CapturingLoggerProvider : ILoggerProvider
{
    private readonly ConcurrentQueue<CapturedLog> _records = new();

    private readonly ConcurrentQueue<string> _scopes = new();

    /// <summary>Every entry logged so far.</summary>
    internal IReadOnlyCollection<CapturedLog> Records => _records;

    /// <summary>Every scope opened so far, as text, since a console with scopes on prints them beside each line.</summary>
    internal IReadOnlyCollection<string> Scopes => _scopes;

    public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, _records, _scopes);

    public void Dispose()
    {
        // Nothing to release; the records outlive the provider on purpose.
    }

    private sealed class CapturingLogger(
        string category,
        ConcurrentQueue<CapturedLog> records,
        ConcurrentQueue<string> scopes) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            scopes.Enqueue(ScopeText(state));
            return NullScope.Instance;
        }

        public bool IsEnabled(LogLevel logLevel) => true;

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

            records.Enqueue(new CapturedLog(category, logLevel, formatter(state, exception), fields, exception));
        }

        // A structured scope's ToString can be its template alone, so its values are written out too.
        private static string ScopeText<TState>(TState state) =>
            state is IEnumerable<KeyValuePair<string, object?>> values
                ? $"{state} {string.Join(' ', values.Select(value => $"{value.Key}={value.Value}"))}"
                : state?.ToString() ?? string.Empty;

        private sealed class NullScope : IDisposable
        {
            internal static NullScope Instance { get; } = new();

            public void Dispose()
            {
                // No scope state to unwind.
            }
        }
    }
}
