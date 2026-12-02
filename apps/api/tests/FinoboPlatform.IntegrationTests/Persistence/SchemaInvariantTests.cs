using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Persistence;

/// <summary>
/// The role model, asserted against the live catalogue, because <c>alter policy</c> renames
/// leave the SQL text stale. The only check on the tables without subject policies.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class SchemaInvariantTests(PlatformDatabaseFixture database)
{
    /// <summary>Hard-coded, so a new table forces a deliberate look at this file.</summary>
    private const int PlatformTableCount = 20;

    /// <summary>
    /// Every role in the model. The runner cannot grant <c>BYPASSRLS</c>, so a role holding it
    /// came from elsewhere and sits outside every policy.
    /// </summary>
    private static readonly string[] ModelRoles =
        ["authenticated", "finobo_app", "finobo_definer", "finobo_owner", "service_role"];

    /// <summary>
    /// Every base table in the schema. <c>relkind in ('r', 'p')</c> rather than <c>'r'</c> alone:
    /// a partitioned table carries its own <c>relrowsecurity</c> and would otherwise go
    /// uncovered.
    /// </summary>
    private const string PlatformTablesSql =
        """
        select c.relname::text as "Value"
          from pg_catalog.pg_class c
          join pg_catalog.pg_namespace n on n.oid = c.relnamespace
         where n.nspname = 'platform'
           and c.relkind in ('r', 'p')
        """;

    private const string ForcedTablesSql =
        PlatformTablesSql + " and c.relrowsecurity and c.relforcerowsecurity";

    private const string OwnedTablesSql =
        PlatformTablesSql + " and pg_catalog.pg_get_userbyid(c.relowner) = 'finobo_owner'";

    /// <summary>
    /// One policy naming both backend roles: a table reachable by only one is a silent
    /// half-failure that counting policies per role would miss.
    /// </summary>
    private const string TablesWithABackendPolicySql = PlatformTablesSql +
        """
         and exists (
           select 1
             from pg_catalog.pg_policy p
            where p.polrelid = c.oid
              and p.polcmd = '*'
              and p.polpermissive
              and array(select pg_catalog.pg_get_userbyid(role)::text
                          from unnest(p.polroles) as role order by 1)
                  = array['finobo_definer', 'service_role']::text[])
        """;

    private const string TablesWithNoSubjectPolicySql = PlatformTablesSql +
        " and 1 = (select count(*) from pg_catalog.pg_policy p where p.polrelid = c.oid)";

    private const string BypassingRolesSql =
        """
        select rolname::text as "Value"
          from pg_catalog.pg_roles
         where rolbypassrls
        """;

    private const string ApplicationMembershipsSql =
        """
        select granted.rolname::text || ' inherit=' || membership.inherit_option::text
             || ' set=' || membership.set_option::text as "Value"
          from pg_catalog.pg_auth_members as membership
          join pg_catalog.pg_roles as member on member.oid = membership.member
          join pg_catalog.pg_roles as granted on granted.oid = membership.roleid
         where member.rolname = 'finobo_app'
        """;

    public static TheoryData<string> PolicylessTableNames => new(PolicylessTables.DenyNotes.Keys);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_platform_table_forces_row_level_security_and_is_owned_by_finobo_owner()
    {
        var tables = await TableNames(PlatformTablesSql);

        Assert.Equal(tables, await TableNames(ForcedTablesSql));
        Assert.Equal(tables, await TableNames(OwnedTablesSql));
        Assert.Equal(PlatformTableCount, tables.Count);
    }

    [Fact]
    public async Task Every_platform_table_carries_one_backend_policy_naming_both_backend_roles()
    {
        var tables = await TableNames(PlatformTablesSql);

        Assert.Equal(tables, await TableNames(TablesWithABackendPolicySql));
    }

    [Fact]
    public async Task A_table_whose_only_policy_is_the_backend_one_carries_a_deny_note()
    {
        Assert.Equal(
            PolicylessTables.DenyNotes.Keys.Order(StringComparer.Ordinal),
            await TableNames(TablesWithNoSubjectPolicySql));
    }

    [Fact]
    public async Task No_role_in_the_model_holds_bypassrls()
    {
        var bypassing = await TableNames(BypassingRolesSql);

        Assert.Empty(ModelRoles.Intersect(bypassing, StringComparer.Ordinal));
    }

    [Fact]
    public async Task The_application_role_inherits_nothing_and_may_assume_both_scopes()
    {
        var memberships = await TableNames(ApplicationMembershipsSql);

        Assert.Equal(
            ["authenticated inherit=false set=true", "service_role inherit=false set=true"],
            memberships);
    }

    [Theory]
    [MemberData(nameof(PolicylessTableNames))]
    public async Task A_table_with_no_subject_policy_is_out_of_reach_from_a_user_scope(string table)
    {
        var person = await database.NewPersonAsync(Cancellation);
        var rule = PolicylessTables.DenyNotes[table];

        var rowId = await database.QueryAsServiceRole(
            services => rule.Seed(services.Context(), person, Cancellation));
        var seeded = await database.QueryAsServiceRole(
            services => rule.Rows(services.Context(), rowId, Cancellation));

        var ownPersonRows = 0;
        var refusal = await Assert.ThrowsAsync<PostgresException>(() => database.RunAsAuthenticated(
            person.AuthUserId,
            async services =>
            {
                // Inside the same scope and ahead of the refused read, so the 42501 below cannot
                // equally be a scope that never entered authenticated.
                ownPersonRows = await services.Context().People
                    .CountAsync(row => row.Id == person.PersonId, Cancellation);

                await rule.Rows(services.Context(), rowId, Cancellation);
            },
            Cancellation));

        Assert.Equal(1, seeded);
        Assert.Equal(1, ownPersonRows);
        Assert.Equal("42501", refusal.SqlState);
        Assert.Equal($"permission denied for table {table}", refusal.MessageText);
    }

    /// <summary>
    /// The values one of the statements above returns, sorted in C#: the database's own
    /// <c>order by</c> is collation-dependent, and these names carry underscores that a locale
    /// collation weighs differently from an ordinal one.
    /// </summary>
    private async Task<IReadOnlyList<string>> TableNames(string sql)
    {
        var names = await database.QueryAsServiceRole(async services => await services.Context()
            .Database
            .SqlQueryRaw<string>(sql)
            .ToListAsync(Cancellation));

        return [.. names.Order(StringComparer.Ordinal)];
    }
}
