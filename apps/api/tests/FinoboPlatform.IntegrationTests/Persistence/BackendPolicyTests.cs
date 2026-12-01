using FinoboPlatform.Infrastructure.Persistence.Scopes;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Persistence;

/// <summary>What the backend policy grants; no role holds <c>BYPASSRLS</c>, so it carries every backend read.</summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class BackendPolicyTests(PlatformDatabaseFixture database)
{
    private const string PersonRowSql =
        """
        select count(*)::int as "Value" from platform.person where id = {0}
        """;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_owner_of_the_tables_sees_none_of_the_rows_a_backend_scope_sees()
    {
        var person = await database.NewPersonAsync(Cancellation);

        var throughTheBackend = await database.QueryAsServiceRole(
            services => PersonRows(services, person.PersonId));
        var asTheOwner = await OwnerSeesAsync(person.PersonId);

        Assert.Equal(1, throughTheBackend);
        Assert.Equal(0, asTheOwner);
    }

    [Fact]
    public async Task Dropping_the_backend_policy_makes_a_backend_read_answer_nothing_rather_than_fail()
    {
        var person = await database.NewPersonAsync(Cancellation);

        var withThePolicy = await database.QueryAsServiceRole(
            services => PersonRows(services, person.PersonId));

        var withoutThePolicy = await database.WithoutBackendPolicyAsync(
            "person",
            () => database.QueryAsServiceRole(services => PersonRows(services, person.PersonId)));

        var restored = await database.QueryAsServiceRole(
            services => PersonRows(services, person.PersonId));

        Assert.Equal(1, withThePolicy);

        // RLS filters rather than raises, so the onboarding write path would quietly see nothing.
        Assert.Equal(0, withoutThePolicy);
        Assert.Equal(1, restored);
    }

    private static Task<int> PersonRows(IServiceProvider services, Guid personId) =>
        services.Context()
            .Database
            .SqlQueryRaw<int>(PersonRowSql, personId)
            .SingleAsync(Cancellation);

    /// <summary>Its own container, because both fixture providers are bound to the application role.</summary>
    private async Task<int> OwnerSeesAsync(Guid personId)
    {
        await using var provider = PlatformDatabaseFixture.BuildProvider(
            database.SchemaOwnerConnectionString,
            ScopeTripwire.Disarmed);
        await using var scope = provider.CreateAsyncScope();

        return await PersonRows(scope.ServiceProvider, personId);
    }
}
