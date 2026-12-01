namespace FinoboPlatform.Infrastructure.Telemetry.PostHog;

/// <summary>Builds the property bag every captured event carries.</summary>
internal static class AnalyticsProperties
{
    private const string SourceProperty = "source";

    private const string EnvironmentProperty = "environment";

    /// <summary>Marks the event as server-side, separating it from the web SDK's.</summary>
    internal const string SourceValue = "api";

    /// <summary>
    /// Copies the caller's properties and stamps the two the API always adds — last, so a
    /// caller cannot relabel where an event came from.
    /// </summary>
    internal static Dictionary<string, object> WithOrigin(
        IReadOnlyDictionary<string, object>? properties,
        string environment)
    {
        var captured = properties is null
            ? []
            : new Dictionary<string, object>(properties, StringComparer.Ordinal);

        captured[SourceProperty] = SourceValue;
        captured[EnvironmentProperty] = environment;
        return captured;
    }
}
