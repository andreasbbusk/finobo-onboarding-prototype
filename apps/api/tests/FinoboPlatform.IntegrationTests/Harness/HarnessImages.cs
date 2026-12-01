namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>
/// The harness's image, pinned by tag. Only the registry is overridable, because upstream
/// rate-limits CI's shared egress (<c>.github/workflows/mirror-test-images.yml</c>).
/// </summary>
internal static class HarnessImages
{
    /// <summary>Registry to pull from, e.g. <c>ghcr.io/owner/repo</c>; unset means upstream.</summary>
    private const string SourceVariable = "FINOBO_TEST_IMAGE_SOURCE";

    // The mirror workflow parses the constants below by their "<x>Image" and "<x>Upstream" names.
    /// <summary>The database image; <c>.devcontainer/docker-compose.yml</c> pins the same tag.</summary>
    private const string PostgresImage = "postgres:17.11";

    /// <summary>Where the Postgres image comes from when nothing overrides the registry.</summary>
    private const string PostgresUpstream = "docker.io/library";

    /// <summary>The Postgres image, qualified with the configured registry.</summary>
    internal static string Postgres => Qualify(PostgresImage, PostgresUpstream);

    private static string Qualify(string image, string upstream)
    {
        var configured = Environment.GetEnvironmentVariable(SourceVariable);

        // An override that is set but empty is a CI expression that resolved to
        // nothing, not a request for a registry named "".
        var source = string.IsNullOrWhiteSpace(configured) ? upstream : configured;

        return $"{source}/{image}";
    }
}
