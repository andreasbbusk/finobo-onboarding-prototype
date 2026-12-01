using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Persistence;

/// <summary>
/// The one column-level grant: an <c>authenticated</c> scope may update five columns of its own person
/// row and gets <c>42501</c> on <c>email</c>, <c>phone</c> and <c>auth_user_id</c>. Each refusal is
/// paired with an allowed column, since an unscoped statement answers the same <c>42501</c>.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class PersonColumnGrantTests(PlatformDatabaseFixture database)
{
    /// <summary>
    /// Every column of <c>platform.person</c> the <c>authenticated</c> role may
    /// update, read from the catalogue rather than from the migration text.
    /// </summary>
    private const string UpdatableColumnsSql =
        """
        select a.attname::text as "Value"
          from pg_catalog.pg_attribute a
         where a.attrelid = 'platform.person'::regclass
           and a.attnum > 0
           and not a.attisdropped
           and has_column_privilege('authenticated', a.attrelid, a.attnum, 'update')
        """;

    public static TheoryData<string> GrantedColumnNames => new(PersonColumnGrants.Granted.Keys);

    public static TheoryData<string> RefusedColumnNames => new(PersonColumnGrants.Refused.Keys);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(GrantedColumnNames))]
    public async Task A_granted_column_updates_the_subjects_own_person_row(string column)
    {
        var person = await database.NewPersonAsync(Cancellation);
        var rule = PersonColumnGrants.Granted[column];

        var before = await ReadAsServiceRole(rule, person.PersonId);
        var changed = await database.QueryAsAuthenticated(
            person.AuthUserId,
            services => rule.Write(services.Context(), person.PersonId, Cancellation),
            Cancellation);
        var after = await ReadAsServiceRole(rule, person.PersonId);

        Assert.Equal(1, changed);
        Assert.NotEqual(rule.Marker, before);
        Assert.Equal(rule.Marker, after);
    }

    [Theory]
    [MemberData(nameof(RefusedColumnNames))]
    public async Task An_ungranted_column_is_refused_on_the_subjects_own_person_row(string column)
    {
        var person = await database.NewPersonAsync(Cancellation);
        var rule = PersonColumnGrants.Refused[column];
        var before = await ReadAsServiceRole(rule, person.PersonId);

        // The control commits in a scope of its own, because a refusal aborts its transaction:
        // pairing the two inside one scope would roll the control back and leave nothing to read.
        var changed = await database.QueryAsAuthenticated(
            person.AuthUserId,
            services => PersonColumnGrants.Control.Write(services.Context(), person.PersonId, Cancellation),
            Cancellation);

        var refusal = await Assert.ThrowsAsync<PostgresException>(() => database.RunAsAuthenticated(
            person.AuthUserId,
            services => rule.Write(services.Context(), person.PersonId, Cancellation),
            Cancellation));

        Assert.Equal(1, changed);
        AssertRefusedByTheColumnGrant(refusal);
        Assert.Equal(PersonColumnGrants.Control.Marker, await ReadAsServiceRole(PersonColumnGrants.Control, person.PersonId));
        Assert.Equal(before, await ReadAsServiceRole(rule, person.PersonId));
    }

    [Fact]
    public async Task The_update_grant_names_exactly_the_five_columns_the_matrix_covers()
    {
        var updatable = await database.QueryAsServiceRole(async services => await services.Context()
            .Database
            .SqlQueryRaw<string>(UpdatableColumnsSql)
            .ToListAsync(Cancellation));

        Assert.Equal(
            PersonColumnGrants.Granted.Keys.Order(StringComparer.Ordinal),
            updatable.Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// A policy refusal phrases itself differently — <c>row-level security policy</c> — and that
    /// is the one neighbouring mechanism the message can separate; the rest is the control.
    /// </summary>
    private static void AssertRefusedByTheColumnGrant(PostgresException refusal)
    {
        Assert.Equal("42501", refusal.SqlState);
        Assert.Equal("permission denied for table person", refusal.MessageText);
    }

    private Task<string?> ReadAsServiceRole(PersonColumnGrants.PersonColumn rule, Guid personId) =>
        database.QueryAsServiceRole(services => rule.Read(services.Context(), personId, Cancellation));
}
