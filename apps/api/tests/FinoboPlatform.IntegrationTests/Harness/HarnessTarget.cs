namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>The one switch between the container and an external server. See <c>docs/api/reference/integration-harness.md</c>.</summary>
public static class HarnessTarget
{
    /// <summary>The server's host, optionally <c>host:port</c>. Unset means Testcontainers.</summary>
    internal const string ServerVariable = "FINOBO_HARNESS_SERVER";

    // Read once, so the skip conditions and the fixture cannot disagree. A configuration
    // error is cached too and rethrown to every reader.
    private static readonly Lazy<ExternalServerSettings?> External =
        new(() => ExternalServerSettings.From(Environment.GetEnvironmentVariable));

    /// <summary>Whether this run targets an external server rather than its own container.</summary>
    /// <exception cref="InvalidOperationException">The external server is misconfigured.</exception>
    public static bool IsExternal => External.Value is not null;

    /// <summary>The external server this run targets.</summary>
    /// <returns>Null when <see cref="ServerVariable"/> is unset.</returns>
    /// <exception cref="InvalidOperationException">The external server is misconfigured.</exception>
    internal static ExternalServerSettings? Settings => External.Value;
}
