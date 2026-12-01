using Xunit;

namespace FinoboPlatform.UnitTests.Support;

/// <summary>Reads the hand-written C# files under <c>apps/api</c>, for the architecture tests that check source shape.</summary>
internal static class ApiSourceTree
{
    /// <summary>Every <c>.cs</c> file under <c>apps/api</c> outside <c>bin/</c> and <c>obj/</c>, ordered by path.</summary>
    internal static IReadOnlyList<CSharpSource> CSharpSources()
    {
        var root = ApiDirectory();
        var files = Directory
            .GetFiles(root, "*.cs", SearchOption.AllDirectories)
            .Select(path => (Absolute: path, Relative: Path.GetRelativePath(root, path)))
            // Relative to root, so a checkout under a folder named bin or obj still finds its sources.
            .Where(file => !IsBuildOutput(file.Relative))
            .OrderBy(file => file.Absolute, StringComparer.Ordinal)
            .Select(file => new CSharpSource(file.Relative, File.ReadAllText(file.Absolute)))
            .ToList();

        Assert.True(files.Count >= 100, $"expected the hand-written C# tree under '{root}'.");

        return files;
    }

    /// <summary>The path's segments, so a rule can match a folder name without caring about the separator.</summary>
    internal static string[] Segments(string path) =>
        path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    private static bool IsBuildOutput(string path)
    {
        var parts = Segments(path);

        return parts.Contains("obj", StringComparer.Ordinal) || parts.Contains("bin", StringComparer.Ordinal);
    }

    private static string ApiDirectory()
    {
        var candidate = new DirectoryInfo(AppContext.BaseDirectory);

        while (candidate is not null)
        {
            var wanted = Path.Combine(candidate.FullName, "apps", "api");
            if (File.Exists(Path.Combine(wanted, "FinoboPlatform.slnx")))
            {
                return wanted;
            }

            candidate = candidate.Parent;
        }

        throw new DirectoryNotFoundException(
            $"No apps/api directory above '{AppContext.BaseDirectory}'. " +
            "These tests have to run from inside the repository.");
    }
}
