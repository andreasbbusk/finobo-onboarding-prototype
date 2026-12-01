using FinoboPlatform.IntegrationTests.Harness;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Persistence;

/// <summary>
/// The scaffold-drift gate: the recorded scaffold over the migrated schema reproduces the committed
/// <c>PlatformDbContext</c> and <c>Persistence/Entities/</c> byte for byte. It rides this collection's
/// container rather than a CI job of its own; see <see cref="PlatformScaffold"/>.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class ScaffoldDriftTests(PlatformDatabaseFixture database)
{
    private const string ExternalSkipReason =
        "Needs the SDK, dotnet-ef and the source tree, which the test image does not carry.";

    [Fact(Skip = ExternalSkipReason, SkipWhen = nameof(HarnessTarget.IsExternal), SkipType = typeof(HarnessTarget))]
    public async Task Re_scaffolding_the_migrated_schema_reproduces_the_committed_context()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var committed = await PlatformScaffold.ReadCommittedAsync(cancellationToken);
        var scaffold = await PlatformScaffold
            .GenerateAsync(database.AdministratorConnectionString, cancellationToken);

        var drift = DriftBetween(committed, scaffold.Files);

        if (drift.Count > 0)
        {
            Assert.Fail(Report(drift, scaffold.Directory));
        }

        scaffold.Directory.Delete(recursive: true);
    }

    private static List<string> DriftBetween(
        IReadOnlyDictionary<string, string> committed,
        IReadOnlyDictionary<string, string> scaffolded)
    {
        // The file set before any content: a report opening on a line of a dropped table's file sends
        // the reader to the wrong question.
        var drift = committed.Keys
            .Except(scaffolded.Keys, StringComparer.Ordinal)
            .Select(name => $"{name}: committed, but the scaffold no longer writes it")
            .Concat(scaffolded.Keys
                .Except(committed.Keys, StringComparer.Ordinal)
                .Select(name => $"{name}: written by the scaffold, but not committed"))
            .ToList();

        drift.AddRange(committed.Keys
            .Intersect(scaffolded.Keys, StringComparer.Ordinal)
            .Where(name => !string.Equals(committed[name], scaffolded[name], StringComparison.Ordinal))
            .Select(name => FirstDifference(name, committed[name], scaffolded[name])));

        return drift;
    }

    private static string FirstDifference(string name, string committed, string scaffolded)
    {
        var expected = committed.Split('\n');
        var actual = scaffolded.Split('\n');

        for (var line = 0; line < Math.Max(expected.Length, actual.Length); line++)
        {
            var left = LineAt(expected, line);
            var right = LineAt(actual, line);

            if (!string.Equals(left, right, StringComparison.Ordinal))
            {
                // Trimmed for the report only; the comparison above is on the raw line, so an indentation-only
                // drift still lands here.
                return $"{name} line {line + 1}:{Environment.NewLine}" +
                    $"    committed: {left.Trim()}{Environment.NewLine}" +
                    $"    scaffold:  {right.Trim()}";
            }
        }

        throw new InvalidOperationException($"{name} was reported as drifted, but every line matches.");
    }

    private static string LineAt(string[] lines, int index) =>
        index < lines.Length ? lines[index] : "<end of file>";

    private static string Report(List<string> drift, DirectoryInfo scaffolded) =>
        string.Join(
            Environment.NewLine,
            [
                $"{drift.Count} generated file(s) no longer match the schema the migrations produce:",
                .. drift.Select(entry => $"  {entry}"),
                string.Empty,
                "The scaffold that produced this has been kept at:",
                $"  {scaffolded.FullName}",
                string.Empty,
                "If the schema change is intended, copy PlatformDbContext.cs and Entities/ from",
                "there over src/FinoboPlatform.Infrastructure/Persistence/. Neither is ever",
                "hand-edited — see 'Re-scaffolding the DbContext' in " +
                "docs/api/reference/data-layer.md.",
            ]);
}
