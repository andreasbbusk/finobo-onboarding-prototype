using Xunit;

namespace FinoboPlatform.UnitTests.Persistence;

/// <summary>
/// Keeps <c>PostgresException.Detail</c> from <c>platform.person</c> out of logs: each person read
/// hands the sanitized message to the unit of work it opens, and <c>PersonDirectory</c>, which
/// opens none, fences in place.
/// </summary>
public sealed class PersonReadDbFailureTests
{
    private const string PersonRepository =
        "apps/api/src/FinoboPlatform.Infrastructure/Persistence/People/PersonRepository.cs";

    private const string PersonDirectory =
        "apps/api/src/FinoboPlatform.Infrastructure/Persistence/Auth/PersonDirectory.cs";

    [Fact]
    public void The_profile_read_hands_its_failure_to_the_fenced_unit_of_work() =>
        Assert.Contains(
            FencedRead(
                "async database => ProfileOf( await Row(database, authUserId)"
                + ".AsNoTracking().SingleOrDefaultAsync(cancellationToken)),"),
            Collapsed(PersonRepository),
            StringComparison.Ordinal);

    [Fact]
    public void The_consents_read_hands_its_failure_to_the_fenced_unit_of_work() =>
        Assert.Contains(
            FencedRead("database => ReadConsentsAsync(database, authUserId, cancellationToken),"),
            Collapsed(PersonRepository),
            StringComparison.Ordinal);

    [Theory]
    [InlineData("DbFailure.Is(")]
    [InlineData("DbFailure.Failed(")]
    public void The_person_directory_lookup_sanitizes_database_failures(string fence) =>
        Assert.Contains(fence, Source(PersonDirectory), StringComparison.Ordinal);

    /// <summary>The call one read has to be: its own work, then the sanitized read failure.</summary>
    private static string FencedRead(string work) =>
        $"scopes.RunAsUserAsync( authUserId, {work} LogReadFailed, PersonMessages.ReadFailed, cancellationToken);";

    /// <summary>The source with whitespace collapsed, so an assertion ignores how the formatter wrapped it.</summary>
    private static string Collapsed(string relativePath) =>
        string.Join(' ', Source(relativePath).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string Source(string relativePath)
    {
        var candidate = new DirectoryInfo(AppContext.BaseDirectory);

        while (candidate is not null)
        {
            var wanted = Path.Combine(candidate.FullName, relativePath);
            if (File.Exists(wanted))
            {
                return File.ReadAllText(wanted);
            }

            candidate = candidate.Parent;
        }

        throw new FileNotFoundException(
            $"No '{relativePath}' above '{AppContext.BaseDirectory}'. " +
            "These tests have to run from inside the repository.");
    }
}
