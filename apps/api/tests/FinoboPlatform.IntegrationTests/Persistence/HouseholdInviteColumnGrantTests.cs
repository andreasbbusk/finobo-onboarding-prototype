using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Persistence;

/// <summary>
/// The one column-level grant on <c>platform.household_invite</c>: an <c>authenticated</c>
/// scope may select every column of its own household's live invite except
/// <c>token_hash</c> and <c>mailed_at</c>. <c>token_hash</c> answers <c>42501</c> rather than
/// a null or an empty result. The refusal alone proves nothing, since <c>42501 permission denied for table household_invite</c>
/// is word for word what an unscoped statement also answers — what names the mechanism is the
/// pairing: the same row and role, granted on <c>id</c> and refused on <c>token_hash</c>.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class HouseholdInviteColumnGrantTests(PlatformDatabaseFixture database)
{
    /// <summary>
    /// Every column of <c>platform.household_invite</c>, read from the catalogue rather than
    /// from the migration text.
    /// </summary>
    private const string DeclaredColumnsSql =
        """
        select a.attname::text as "Value"
          from pg_catalog.pg_attribute a
         where a.attrelid = 'platform.household_invite'::regclass
           and a.attnum > 0
           and not a.attisdropped
        """;

    private const string SelectableColumnsSql =
        DeclaredColumnsSql +
        """
           and has_column_privilege('authenticated', a.attrelid, a.attnum, 'select')
        """;

    /// <summary>
    /// The columns the migration grants. Compared against <c>pg_attribute</c> so a new
    /// column, or a grant that includes <c>token_hash</c>, fails here rather than only
    /// on a hand-picked <c>id</c> probe.
    /// </summary>
    private static readonly string[] GrantedColumns =
    [
        "accepted_at",
        "created_at",
        "expires_at",
        "household_id",
        "id",
        "invited_by_person_id",
        "invited_person_id",
        "revoked_at",
    ];

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_authenticated_caller_selects_id_on_their_own_households_live_invite()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        var id = await database.QueryAsAuthenticated(
            subject.AuthUserId,
            services => services.Context().HouseholdInvites
                .Where(row => row.Id == subject.InviteId)
                .Select(row => row.Id)
                .SingleAsync(Cancellation),
            Cancellation);

        Assert.Equal(subject.InviteId, id);
    }

    [Fact]
    public async Task An_authenticated_caller_cannot_select_token_hash()
    {
        var subject = await database.NewSubjectAsync(Cancellation);

        var refusal = await Assert.ThrowsAsync<PostgresException>(() => database.RunAsAuthenticated(
            subject.AuthUserId,
            services => services.Context().HouseholdInvites
                .Where(row => row.Id == subject.InviteId)
                .Select(row => row.TokenHash)
                .SingleAsync(Cancellation),
            Cancellation));

        Assert.Equal("42501", refusal.SqlState);
        Assert.Equal("permission denied for table household_invite", refusal.MessageText);
    }

    [Fact]
    public async Task The_select_grant_withholds_exactly_token_hash_and_mailed_at()
    {
        var declared = await ColumnNames(DeclaredColumnsSql);
        var selectable = await ColumnNames(SelectableColumnsSql);

        Assert.Equal(GrantedColumns, selectable);
        Assert.Equal(
            GrantedColumns.Append("token_hash").Append("mailed_at").Order(StringComparer.Ordinal),
            declared);
    }

    private async Task<IReadOnlyList<string>> ColumnNames(string sql)
    {
        var names = await database.QueryAsServiceRole(async services => await services.Context()
            .Database
            .SqlQueryRaw<string>(sql)
            .ToListAsync(Cancellation));

        return [.. names.Order(StringComparer.Ordinal)];
    }
}
