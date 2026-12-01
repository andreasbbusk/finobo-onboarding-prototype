namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>A log record as an OTLP export request carried it.</summary>
/// <param name="TraceId">Lower-case hex; empty for a line written outside any trace.</param>
/// <param name="SpanId">Lower-case hex; empty for a line written outside any trace.</param>
/// <param name="Body">The message, where it was a string.</param>
/// <param name="Attributes">The string- and double-valued attributes; other value types are left out.</param>
internal sealed record ExportedLog(string TraceId, string SpanId, string? Body, IReadOnlyDictionary<string, object> Attributes);
