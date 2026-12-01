namespace FinoboPlatform.Infrastructure.Telemetry.PostHog;

/// <summary>Configuration for server-side product analytics.</summary>
public sealed class AnalyticsOptions
{
    /// <summary>Configuration section this binds from.</summary>
    public const string SectionName = "Analytics";

    /// <summary>A Finobo reverse-proxied ingest endpoint, not PostHog's own host.</summary>
    public const string DefaultHost = "https://d.finobo.dk";

    /// <summary>PostHog project token. Unset means capture is disabled.</summary>
    public string? ProjectToken { get; set; }

    /// <summary>PostHog ingest host.</summary>
    public string Host { get; set; } = DefaultHost;

    /// <summary>The <c>environment</c> property on every event; the host overwrites it.</summary>
    public string Environment { get; set; } = "development";
}
