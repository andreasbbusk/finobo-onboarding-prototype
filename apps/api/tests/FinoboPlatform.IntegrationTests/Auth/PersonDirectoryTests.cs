using FinoboPlatform.Core.Auth;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.IntegrationTests.Harness;
using Npgsql;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Auth;

/// <summary>
/// The <c>auth_user_id</c> to <c>platform.person.id</c> mapping in the caller's RLS scope, against
/// Postgres because what makes it safe is <c>person: select own</c> rather than the <c>where</c> clause.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class PersonDirectoryTests(PlatformDatabaseFixture database)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Another_callers_person_is_invisible()
    {
        var caller = await database.NewPersonAsync(Cancellation);
        var other = await database.NewPersonAsync(Cancellation);

        var (own, foreign) = await database.QueryAsAuthenticated(
            caller.AuthUserId,
            async services =>
            {
                var directory = services.Directory();

                return (await directory.FindPersonIdAsync(caller.AuthUserId, Cancellation),
                        await directory.FindPersonIdAsync(other.AuthUserId, Cancellation));
            },
            Cancellation);

        Assert.Equal(caller.PersonId, own);
        Assert.Null(foreign);
    }

    [Fact]
    public async Task A_refused_lookup_is_a_500_rather_than_a_raw_postgres_exception()
    {
        var person = await database.NewPersonAsync(Cancellation);

        var failure = await database.WithoutSelectAsync(
            "platform.person",
            "authenticated",
            () => Assert.ThrowsAsync<InternalErrorException>(() => database.QueryAsAuthenticated(
                person.AuthUserId,
                services => services.Directory().FindPersonIdAsync(person.AuthUserId, Cancellation),
                Cancellation)));

        Assert.Equal(AuthMessages.PersonLookupFailed, failure.Message);
        Assert.Equal("42501", Assert.IsType<PostgresException>(failure.InnerException).SqlState);
    }
}
