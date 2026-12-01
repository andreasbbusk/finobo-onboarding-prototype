using System.Text.RegularExpressions;
using Xunit;

namespace FinoboPlatform.UnitTests.Persistence;

/// <summary>
/// The fence that keeps the open-run-commit triad in
/// <c>PlatformScopeFactoryExtensions</c> rather than recopied under a fourth name.
/// </summary>
public sealed partial class RepositoryScopeUsageTests
{
    private static readonly string[] HandOpenedScope =
    [
        ".ForUserAsync(",
        ".ForBackendAsync(",
        "await using var scope",
    ];

    [Fact]
    public void No_repository_opens_a_scope_by_hand()
    {
        foreach (var file in RepositorySources())
        {
            foreach (var fingerprint in HandOpenedScope)
            {
                Assert.False(
                    file.Source.Contains(fingerprint, StringComparison.Ordinal),
                    $"{file.RelativePath} opens a scope by hand ({fingerprint}).");
            }
        }
    }

    [Fact]
    public void Every_repository_runs_work_through_the_factory_extensions()
    {
        Assert.All(
            RepositorySources().Where(file => !IsFacade(file)),
            file => Assert.True(
                file.Source.Contains("RunAsUserAsync(", StringComparison.Ordinal)
                    || file.Source.Contains("RunAsBackendAsync(", StringComparison.Ordinal),
                $"{file.RelativePath} never calls RunAsUserAsync or RunAsBackendAsync."));
    }

    /// <summary>A repository that runs no work itself and hands its scope factory on instead.</summary>
    private static bool IsFacade(RepositorySource file) =>
        file.RelativePath.EndsWith("Repository.cs", StringComparison.Ordinal)
        && AreaClassesOf(file).Any();

    /// <summary>The sibling files of the classes a repository constructs over its <c>scopes</c>.</summary>
    private static IEnumerable<string> AreaClassesOf(RepositorySource file) =>
        AreaConstruction().Matches(file.Source)
            .Select(match => Path.Combine(
                Path.GetDirectoryName(file.RelativePath) ?? string.Empty,
                match.Groups["type"].Value + ".cs"));

    [GeneratedRegex(@"new (?<type>\w+)\(scopes\b")]
    private static partial Regex AreaConstruction();

    private static List<RepositorySource> RepositorySources()
    {
        var persistence = PersistenceDirectory();
        var repositories = Directory
            .GetFiles(persistence, "*Repository.cs", SearchOption.AllDirectories)
            .Select(path => Source(persistence, path))
            .ToList();

        // A facade's area classes carry the repository's work, so the fence reads them too.
        var areas = repositories
            .SelectMany(AreaClassesOf)
            .Select(area => Source(persistence, Path.Combine(persistence, area)));

        var files = repositories
            .Concat(areas)
            .DistinctBy(file => file.RelativePath)
            .OrderBy(file => file.RelativePath, StringComparer.Ordinal)
            .ToList();

        // A glob that silently matches nothing would pass both facts vacuously.
        const int knownRepositories = 11;
        Assert.True(
            files.Count >= knownRepositories,
            $"expected at least {knownRepositories} persistence repositories under '{persistence}', found {files.Count}.");

        return files;
    }

    private static RepositorySource Source(string persistence, string path) =>
        new(Path.GetRelativePath(persistence, path), File.ReadAllText(path));

    private static string PersistenceDirectory()
    {
        var candidate = new DirectoryInfo(AppContext.BaseDirectory);

        while (candidate is not null)
        {
            var wanted = Path.Combine(
                candidate.FullName,
                "apps",
                "api",
                "src",
                "FinoboPlatform.Infrastructure",
                "Persistence");

            if (Directory.Exists(wanted))
            {
                return wanted;
            }

            candidate = candidate.Parent;
        }

        throw new DirectoryNotFoundException(
            $"No persistence directory above '{AppContext.BaseDirectory}'. " +
            "These tests have to run from inside the repository.");
    }

    private sealed record RepositorySource(string RelativePath, string Source);
}
