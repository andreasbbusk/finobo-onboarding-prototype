using System.Globalization;
using FinoboPlatform.Core.ServiceTokens.Administration;

namespace FinoboPlatform.Tools;

/// <summary>
/// Lays the CLI's <c>list</c> out as a table. Timestamps render in UTC, because the
/// operator comparing two of them is comparing an application clock against itself.
/// </summary>
internal static class ServiceTokenTable
{
    private const string TimestampFormat = "yyyy-MM-dd HH:mm:ss'Z'";

    private const string Absent = "-";

    private static readonly string[] Headers = ["id", "name", "created_at", "expires_at", "last_used_at"];

    /// <summary>Renders one row per token, under a header and a rule.</summary>
    /// <returns>The lines to print, column-aligned; header and rule only when empty.</returns>
    internal static IReadOnlyList<string> Render(IReadOnlyList<ServiceTokenSummary> tokens)
    {
        ArgumentNullException.ThrowIfNull(tokens);

        var rows = tokens.Select(Cells).ToList();
        var widths = Headers
            .Select((header, column) => rows.Aggregate(header.Length, (widest, row) => Math.Max(widest, row[column].Length)))
            .ToArray();

        return
        [
            Row(Headers, widths),
            Row([.. widths.Select(width => new string('-', width))], widths),
            .. rows.Select(row => Row(row, widths)),
        ];
    }

    private static string[] Cells(ServiceTokenSummary token) =>
    [
        token.Id.ToString("d", CultureInfo.InvariantCulture),
        token.Name,
        Timestamp(token.CreatedAt),
        Timestamp(token.ExpiresAt),
        Timestamp(token.LastUsedAt),
    ];

    private static string Timestamp(DateTimeOffset? instant) =>
        instant?.UtcDateTime.ToString(TimestampFormat, CultureInfo.InvariantCulture) ?? Absent;

    private static string Row(IReadOnlyList<string> cells, int[] widths) =>
        string.Join("  ", cells.Select((cell, column) => cell.PadRight(widths[column]))).TrimEnd();
}
