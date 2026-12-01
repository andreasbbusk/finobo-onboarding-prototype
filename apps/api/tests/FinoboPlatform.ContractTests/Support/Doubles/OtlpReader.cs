using System.Buffers.Binary;
using System.Text;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>
/// Reads the spans, log records and resources out of a protobuf <c>ExportTraceServiceRequest</c> or
/// <c>ExportLogsServiceRequest</c>, by the field numbers in opentelemetry-proto's <c>trace.proto</c>, <c>logs.proto</c>,
/// <c>resource.proto</c>, <c>common.proto</c> and their service files.
/// </summary>
internal static class OtlpReader
{
    private const int Varint = 0;

    private const int Fixed64 = 1;

    private const int LengthDelimited = 2;

    private const int Fixed32 = 5;

    /// <summary>Every span in the request.</summary>
    internal static IEnumerable<ExportedSpan> Spans(byte[] request) =>
        Fields(request, 1) // ResourceSpans
            .SelectMany(resourceSpans => Fields(resourceSpans, 2)) // ScopeSpans
            .SelectMany(scopeSpans => Fields(scopeSpans, 2)) // Span
            .Select(ToSpan);

    /// <summary>Every log record in the request.</summary>
    internal static IEnumerable<ExportedLog> Logs(byte[] request) =>
        Fields(request, 1) // ResourceLogs
            .SelectMany(resourceLogs => Fields(resourceLogs, 2)) // ScopeLogs
            .SelectMany(scopeLogs => Fields(scopeLogs, 2)) // LogRecord
            .Select(ToLog);

    /// <summary>The attributes of every resource in the request, which sits first in ResourceSpans and ResourceLogs alike.</summary>
    internal static IEnumerable<IReadOnlyDictionary<string, object>> Resources(byte[] request) =>
        Fields(request, 1) // ResourceSpans or ResourceLogs
            .Select(resource => Attributes(Fields(resource, 1).Single(), 1)); // Resource

    private static ExportedSpan ToSpan(byte[] span) => new(
        Convert.ToHexStringLower(Fields(span, 1).Single()),
        Convert.ToHexStringLower(Fields(span, 2).Single()),
        Convert.ToHexStringLower(Fields(span, 4).SingleOrDefault() ?? []),
        Text(Fields(span, 5).Single()),
        Attributes(span, 9),
        Fields(span, 11).Count,
        Fields(span, 13).Count);

    private static ExportedLog ToLog(byte[] log) => new(
        Convert.ToHexStringLower(Fields(log, 9).SingleOrDefault() ?? []),
        Convert.ToHexStringLower(Fields(log, 10).SingleOrDefault() ?? []),
        (string?)Value(Fields(log, 5).Single()),
        Attributes(log, 6));

    // A Span, a LogRecord and a Resource carry their attributes as KeyValue messages, under different field numbers.
    private static Dictionary<string, object> Attributes(byte[] message, int number) =>
        Fields(message, number)
            .Select(attribute => (Key: Text(Fields(attribute, 1).Single()), Value: Value(Fields(attribute, 2).Single())))
            .Where(attribute => attribute.Value is not null)
            .ToDictionary(attribute => attribute.Key, attribute => attribute.Value!);

    // AnyValue's string_value and double_value; the other kinds come back null.
    private static object? Value(byte[] anyValue) =>
        Fields(anyValue, 1) is [var text] ? Text(text)
        : Fields(anyValue, 4) is [var number] ? BinaryPrimitives.ReadDoubleLittleEndian(number)
        : null;

    private static string Text(byte[] utf8) => Encoding.UTF8.GetString(utf8);

    /// <summary>The length-delimited and 64-bit fields numbered <paramref name="number"/>; varints and 32-bit fields are skipped.</summary>
    private static List<byte[]> Fields(byte[] message, int number)
    {
        var fields = new List<byte[]>();
        var position = 0;
        while (position < message.Length)
        {
            var key = ReadVarint(message, ref position);
            var wireType = (int)(key & 7);
            var length = wireType switch
            {
                Varint => SkipVarint(message, ref position),
                Fixed64 => 8,
                LengthDelimited => (int)ReadVarint(message, ref position),
                Fixed32 => 4,
                _ => throw new InvalidDataException($"Protobuf wire type {wireType} is not one OTLP uses."),
            };

            if ((int)(key >> 3) == number && wireType is LengthDelimited or Fixed64)
            {
                fields.Add(message[position..(position + length)]);
            }

            position += length;
        }

        return fields;
    }

    private static int SkipVarint(byte[] message, ref int position)
    {
        ReadVarint(message, ref position);
        return 0;
    }

    private static ulong ReadVarint(byte[] message, ref int position)
    {
        ulong value = 0;
        var shift = 0;
        byte current;
        do
        {
            current = message[position++];
            value |= (ulong)(current & 0x7F) << shift;
            shift += 7;
        }
        while ((current & 0x80) != 0);

        return value;
    }
}
