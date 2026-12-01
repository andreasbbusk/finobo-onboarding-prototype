namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>
/// Locates repository-relative inputs by walking up until a known directory appears, whatever the
/// depth of <c>bin/Debug/net10.0</c> or a publish layout.
/// </summary>
internal static class RepositoryLayout
{
    /// <summary>The .NET solution directory, relative to the repository root.</summary>
    private const string SolutionRelativePath = "apps/api";

    /// <summary>
    /// The <c>apps/api</c> directory, the only one a scaffold subprocess can start from: <c>dotnet</c>
    /// finds <c>global.json</c> and the <c>dotnet-ef</c> manifest by walking up from it.
    /// </summary>
    internal static DirectoryInfo SolutionDirectory() => Locate(SolutionRelativePath);

    private static DirectoryInfo Locate(string relativePath)
    {
        var candidate = new DirectoryInfo(AppContext.BaseDirectory);

        while (candidate is not null)
        {
            var wanted = new DirectoryInfo(Path.Combine(candidate.FullName, relativePath));
            if (wanted.Exists)
            {
                return wanted;
            }

            candidate = candidate.Parent;
        }

        throw new DirectoryNotFoundException(
            $"No '{relativePath}' directory above '{AppContext.BaseDirectory}'. " +
            "The integration harness has to run from inside the repository.");
    }
}
