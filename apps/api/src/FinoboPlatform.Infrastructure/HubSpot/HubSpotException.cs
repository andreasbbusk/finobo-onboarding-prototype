using System.Globalization;

namespace FinoboPlatform.Infrastructure.HubSpot;

/// <summary>The one exception a HubSpot call throws: never the response body or anything the call was about.</summary>
public sealed class HubSpotException : Exception
{
    /// <param name="operation">The call's identifier-free name, such as <c>account-info</c>.</param>
    /// <param name="status">The status HubSpot answered with, where it answered.</param>
    /// <param name="category">HubSpot's error <c>category</c>, where its error body carried one.</param>
    internal HubSpotException(
        string operation,
        HubSpotFailureKind kind,
        int? status = null,
        string? category = null,
        Exception? innerException = null)
        : base(Describe(operation, kind, status, category), innerException)
    {
        Kind = kind;
        Status = status;
        Category = category;
    }

    /// <summary>Why the call has no answer.</summary>
    public HubSpotFailureKind Kind { get; }

    /// <summary>The status HubSpot answered with; <see langword="null"/> where it never answered.</summary>
    public int? Status { get; }

    /// <summary>HubSpot's error <c>category</c>, such as <c>VALIDATION_ERROR</c>, where it sent one.</summary>
    public string? Category { get; }

    private static string Describe(string operation, HubSpotFailureKind kind, int? status, string? category)
    {
        var code = status is { } answered ? string.Create(CultureInfo.InvariantCulture, $"status {answered}") : null;
        var detail = string.Join(", ", new[] { code, category }.OfType<string>());

        return detail.Length == 0 ? $"HubSpot {operation} failed: {kind}" : $"HubSpot {operation} failed: {kind} ({detail})";
    }
}
