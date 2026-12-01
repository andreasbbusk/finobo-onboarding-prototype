using System.Diagnostics;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>
/// Re-runs the recorded <c>dotnet ef dbcontext scaffold</c> against a live database for a byte
/// comparison with the committed files, as a subprocess because the recorded command is the subject.
/// </summary>
internal static class PlatformScaffold
{
    /// <summary>The context class name the recorded command passes to <c>--context</c>.</summary>
    private const string ContextName = "PlatformDbContext";

    /// <summary>The one context file a scaffold run writes.</summary>
    private const string ContextFileName = $"{ContextName}.cs";

    /// <summary>The subdirectory a scaffold run writes its entities into.</summary>
    private const string EntitiesDirectoryName = "Entities";

    /// <summary>The project the recorded command scaffolds into, relative to the solution.</summary>
    private const string InfrastructureProject = "src/FinoboPlatform.Infrastructure";

    /// <summary>Where the committed generated files live.</summary>
    private const string PersistenceRelativePath = $"{InfrastructureProject}/Persistence";

    /// <summary>Scaffolds into a temporary directory.</summary>
    /// <returns>The directory and its files; the caller owns it, and a failing gate keeps it as the remedy.</returns>
    internal static async Task<ScaffoldOutput> GenerateAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
        var output = Directory.CreateTempSubdirectory("finobo-scaffold-");

        // The manifest is found by walking up from the working directory, which is why every
        // one of these runs from the solution directory.
        await RunAsync("dotnet tool restore", ["tool", "restore"], cancellationToken);
        await RunAsync(
            "dotnet dotnet-ef dbcontext scaffold",
            ScaffoldArguments(connectionString, output),
            cancellationToken);

        var files = await ReadAsync(output, cancellationToken);

        return new ScaffoldOutput(output, files);
    }

    /// <summary>
    /// The generated files as they are committed, keyed the same way as a scaffold run's, so a
    /// missing or an added file shows up as a key rather than as a read that throws.
    /// </summary>
    internal static Task<IReadOnlyDictionary<string, string>> ReadCommittedAsync(
        CancellationToken cancellationToken) =>
        ReadAsync(
            new DirectoryInfo(Path.Combine(
                RepositoryLayout.SolutionDirectory().FullName,
                PersistenceRelativePath)),
            cancellationToken);

    private static IReadOnlyList<string> ScaffoldArguments(string connectionString, DirectoryInfo output) =>
    [
        "dotnet-ef",
        "dbcontext",
        "scaffold",
        connectionString,
        "Npgsql.EntityFrameworkCore.PostgreSQL",
        "--project", InfrastructureProject,
        "--schema", "platform",
        "--context", ContextName,
        "--context-dir", output.FullName,
        "--output-dir", Path.Combine(output.FullName, EntitiesDirectoryName),
        "--namespace", "FinoboPlatform.Infrastructure.Persistence.Entities",
        "--context-namespace", "FinoboPlatform.Infrastructure.Persistence",
        "--no-onconfiguring",
        "--force",
    ];

    /// <summary>
    /// Runs one <c>dotnet</c> command from the solution directory. A failure names the description, not
    /// the arguments, which carry the database password.
    /// </summary>
    private static async Task RunAsync(
        string description,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        using var process = Process.Start(StartInfo(arguments))
            ?? throw new InvalidOperationException($"`{description}` could not be started.");

        // Both streams are drained before the wait, because a process that fills
        // a pipe buffer while nobody reads it never exits.
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);

        var transcript = await output + await error;

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"`{description}` exited {process.ExitCode}.{Environment.NewLine}{transcript}");
        }
    }

    private static ProcessStartInfo StartInfo(IReadOnlyList<string> arguments)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = RepositoryLayout.SolutionDirectory().FullName,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        return start;
    }

    private static async Task<IReadOnlyDictionary<string, string>> ReadAsync(
        DirectoryInfo root,
        CancellationToken cancellationToken)
    {
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);

        foreach (var file in GeneratedFilesIn(root))
        {
            var content = await File.ReadAllTextAsync(file.FullName, cancellationToken);

            files[Path.GetRelativePath(root.FullName, file.FullName)] = Normalise(content);
        }

        return files;
    }

    /// <summary>Only the two generated paths; the rest of <c>Persistence</c> is hand-written.</summary>
    private static IEnumerable<FileInfo> GeneratedFilesIn(DirectoryInfo root)
    {
        var context = new FileInfo(Path.Combine(root.FullName, ContextFileName));
        if (context.Exists)
        {
            yield return context;
        }

        var entities = new DirectoryInfo(Path.Combine(root.FullName, EntitiesDirectoryName));
        if (!entities.Exists)
        {
            yield break;
        }

        foreach (var entity in entities.EnumerateFiles("*.cs"))
        {
            yield return entity;
        }
    }

    /// <summary>
    /// Strips the CRLF the scaffold writes, as the recorded command's <c>sed</c> does; the BOM <c>sed</c>
    /// also removes is already consumed by <see cref="File.ReadAllTextAsync(string, CancellationToken)"/>.
    /// </summary>
    private static string Normalise(string content) =>
        content.Replace("\r\n", "\n", StringComparison.Ordinal);
}
