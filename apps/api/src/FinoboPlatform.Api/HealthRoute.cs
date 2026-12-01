namespace FinoboPlatform.Api;

/// <summary>The health check's path, shared by its mapping and the telemetry that stays quiet about it.</summary>
internal static class HealthRoute
{
    /// <summary>The path the container probes call.</summary>
    internal const string Path = "/health";

    /// <summary>Whether a request path is exactly the health check, compared case-insensitively.</summary>
    internal static bool Matches(string? path) =>
        string.Equals(path, Path, StringComparison.OrdinalIgnoreCase);
}
