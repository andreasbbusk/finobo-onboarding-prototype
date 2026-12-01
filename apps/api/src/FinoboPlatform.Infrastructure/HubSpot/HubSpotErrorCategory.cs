using System.Text.Json;
using System.Text.RegularExpressions;

namespace FinoboPlatform.Infrastructure.HubSpot;

/// <summary>Reads HubSpot's error <c>category</c> off a refusal, and nothing else from its body.</summary>
public static partial class HubSpotErrorCategory
{
    /// <summary>The category, or <see langword="null"/> where the body has none, is too long, or is not HubSpot's JSON.</summary>
    // Every field is optional, and the shape check keeps a gateway page or echoed input out of logs and Sentry.
    internal static async Task<string?> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        using var body = await HubSpotBoundedBody.ReadAsync(response, cancellationToken);

        return body is null ? null : await CategoryAsync(body, cancellationToken);
    }

    /// <summary><paramref name="category"/> where it has HubSpot's shape, so nothing else reaches a log line; otherwise <see langword="null"/>.</summary>
    public static string? Shaped(string? category) => category is not null && CategoryShape().IsMatch(category) ? category : null;

    private static async Task<string?> CategoryAsync(MemoryStream body, CancellationToken cancellationToken)
    {
        try
        {
            using var parsed = await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken);

            return parsed.RootElement.ValueKind == JsonValueKind.Object
                && parsed.RootElement.TryGetProperty("category", out var category)
                && category.ValueKind == JsonValueKind.String
                    ? Shaped(category.GetString())
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    [GeneratedRegex("^[A-Z][A-Z0-9_]{0,63}$")]
    private static partial Regex CategoryShape();
}
