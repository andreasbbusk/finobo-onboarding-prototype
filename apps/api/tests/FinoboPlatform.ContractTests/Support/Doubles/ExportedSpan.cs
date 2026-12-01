namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>A span as an OTLP export request carried it.</summary>
/// <param name="TraceId">Lower-case hex, as Sentry writes it.</param>
/// <param name="SpanId">Lower-case hex.</param>
/// <param name="ParentSpanId">Lower-case hex; empty for a span that starts its trace.</param>
/// <param name="Attributes">The string- and double-valued attributes; other value types are left out.</param>
internal sealed record ExportedSpan(
    string TraceId,
    string SpanId,
    string ParentSpanId,
    string Name,
    IReadOnlyDictionary<string, object> Attributes,
    int EventCount,
    int LinkCount);
