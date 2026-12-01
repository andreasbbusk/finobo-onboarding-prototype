using FinoboPlatform.IntegrationTests.Harness;
using FinoboPlatform.Migrator;
using Npgsql;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Persistence;

/// <summary>
/// The half of the runtime-principal grant that can be measured here.
/// <c>pgaadauth_create_principal</c> exists only on Azure, so that branch runs against a stand-in.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class RuntimePrincipalTests(PlatformDatabaseFixture database)
{
    private const string Principal = "probe_runtime_principal";

    private const string Memberships = "authenticated inherit=false set=true";

    private const string MembershipsSql =
        $"""
        select granted.rolname || ' inherit=' || membership.inherit_option
             || ' set=' || membership.set_option
          from pg_catalog.pg_auth_members as membership
          join pg_catalog.pg_roles as member on member.oid = membership.member
          join pg_catalog.pg_roles as granted on granted.oid = membership.roleid
         where member.rolname = '{Principal}'
         order by granted.rolname
        """;

    private const string LoginShapeSql =
        $"""
        select format('login=%s inherit=%s', rolcanlogin::text, rolinherit::text)
          from pg_catalog.pg_roles where rolname = '{Principal}'
        """;

    private const string RegisteredSql = "select principal from probe_registered";

    /// <summary>
    /// Records what it registered, so the plain <c>create role</c> path cannot pass for it. Installed
    /// in one database only, as Azure installs the real one in <c>postgres</c> only.
    /// </summary>
    private const string StandInRegistrationSql =
        $"""
        create table probe_registered (principal text primary key);

        create function pgaadauth_create_principal(role_name text, is_admin boolean, is_mfa boolean)
        returns text language plpgsql as $body$
        begin
          execute format('create role %I login', role_name);
          insert into probe_registered (principal) values (role_name);

          return role_name;
        end
        $body$;

        -- The server's real columns, which Microsoft's documentation spells rolename, principalType, objectId.
        create function pgaadauth_list_principals(is_admin boolean)
        returns table (rolname name, principaltype text, objectid text, tenantid text, ismfa integer, isadmin integer)
        language sql as $body$
          select principal::name, 'service', gen_random_uuid()::text, gen_random_uuid()::text, 0, 0
            from probe_registered
        $body$;
        """;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private const string ExternalSkipReason =
        "Installs a stand-in pgaadauth_create_principal, which collides with the server's own.";

    private const string AzureRoleSkipReason =
        "Needs a cluster without azure_pg_admin, which the external server has.";

    [Fact(Skip = AzureRoleSkipReason, SkipWhen = nameof(HarnessTarget.IsExternal), SkipType = typeof(HarnessTarget))]
    public async Task A_named_principal_receives_both_scopes_and_inherits_neither()
    {
        await using var probe = await NewDatabaseAsync("principal");
        await using var dataSource = NpgsqlDataSource.Create(probe.ConnectionString);

        try
        {
            await RuntimePrincipal.GrantAsync(dataSource, Principal, Cancellation);

            Assert.Equal(
                [Memberships, "service_role inherit=false set=true"],
                await MembershipsAsync(dataSource));
            Assert.Equal("login=true inherit=false", await probe.ScalarAsync<string>(LoginShapeSql, Cancellation));

            // Again: on Azure the principal already exists, so the converge branch is what runs.
            await RuntimePrincipal.GrantAsync(dataSource, Principal, Cancellation);

            Assert.Equal(
                [Memberships, "service_role inherit=false set=true"],
                await MembershipsAsync(dataSource));
        }
        finally
        {
            await DropRoleAsync(Principal);
        }
    }

    [Fact(Skip = ExternalSkipReason, SkipWhen = nameof(HarnessTarget.IsExternal), SkipType = typeof(HarnessTarget))]
    public async Task A_missing_principal_is_registered_by_the_server_where_the_server_can_register_one()
    {
        await using var probe = await NewRegisteringDatabaseAsync("registered");
        await using var dataSource = NpgsqlDataSource.Create(probe.ConnectionString);

        try
        {
            await RuntimePrincipal.GrantAsync(dataSource, Principal, Cancellation);

            Assert.Equal(Principal, await probe.ScalarAsync<string>(RegisteredSql, Cancellation));
            Assert.Equal(
                [Memberships, "service_role inherit=false set=true"],
                await MembershipsAsync(dataSource));
        }
        finally
        {
            await DropRoleAsync(Principal);
        }
    }

    // A plain login role, which pg_hba refuses for a token login; converging alone does not replace it.
    [Fact(Skip = ExternalSkipReason, SkipWhen = nameof(HarnessTarget.IsExternal), SkipType = typeof(HarnessTarget))]
    public async Task A_plain_login_an_earlier_run_left_is_replaced_by_a_registered_one()
    {
        await using var probe = await NewRegisteringDatabaseAsync("unregistered");
        await probe.ExecuteAsync($"create role {Principal} login", Cancellation);

        await using var dataSource = NpgsqlDataSource.Create(probe.ConnectionString);

        try
        {
            await RuntimePrincipal.GrantAsync(dataSource, Principal, Cancellation);

            Assert.Equal(Principal, await probe.ScalarAsync<string>(RegisteredSql, Cancellation));
            Assert.Equal(
                [Memberships, "service_role inherit=false set=true"],
                await MembershipsAsync(dataSource));
        }
        finally
        {
            await DropRoleAsync(Principal);
        }
    }

    [Fact(Skip = ExternalSkipReason, SkipWhen = nameof(HarnessTarget.IsExternal), SkipType = typeof(HarnessTarget))]
    public async Task A_run_registers_the_principal_in_the_maintenance_database_and_not_the_upgraded_one()
    {
        await using var upgraded = await NewDatabaseAsync("upgraded");
        await using var maintenance = await NewRegisteringDatabaseAsync("maintenance");

        try
        {
            var failure = await PlatformSchema.RunAsync(
                upgraded.ConnectionString,
                new MigratorCommand(SeedDevelopmentData: false, Principal),
                Cancellation,
                maintenanceConnectionString: maintenance.ConnectionString);

            Assert.Null(failure);
            Assert.Equal(Principal, await maintenance.ScalarAsync<string>(RegisteredSql, Cancellation));
        }
        finally
        {
            await DropRoleAsync(Principal);
        }
    }

    [Fact(Skip = AzureRoleSkipReason, SkipWhen = nameof(HarnessTarget.IsExternal), SkipType = typeof(HarnessTarget))]
    public async Task On_Azure_a_database_without_the_registration_function_refuses_to_create_a_plain_login()
    {
        await using var probe = await NewDatabaseAsync("azure");
        await using var dataSource = NpgsqlDataSource.Create(probe.ConnectionString);
        await probe.ExecuteAsync("create role azure_pg_admin nologin", Cancellation);

        try
        {
            var refusal = await Assert.ThrowsAsync<PostgresException>(
                () => RuntimePrincipal.GrantAsync(dataSource, Principal, Cancellation));

            Assert.Contains("exists only in \"postgres\"", refusal.MessageText, StringComparison.Ordinal);
            Assert.Empty(await MembershipsAsync(dataSource));
        }
        finally
        {
            await DropRoleAsync(Principal);
            await DropRoleAsync("azure_pg_admin");
        }
    }

    private static async Task<List<string>> MembershipsAsync(NpgsqlDataSource dataSource)
    {
        var memberships = new List<string>();

        await using var command = dataSource.CreateCommand(MembershipsSql);
        await using var reader = await command.ExecuteReaderAsync(Cancellation);

        while (await reader.ReadAsync(Cancellation))
        {
            memberships.Add(reader.GetString(0));
        }

        return memberships;
    }

    // Roles are cluster-wide; dropping the probe database leaves them behind.
    private async Task DropRoleAsync(string role)
    {
        await using var connection = new NpgsqlConnection(database.AdministratorConnectionString);
        await connection.OpenAsync(CancellationToken.None);

        await using var drop = connection.CreateCommand();
        drop.CommandText = $"drop role if exists {role}";

        await drop.ExecuteNonQueryAsync(CancellationToken.None);
    }

    private async Task<ThrowawayDatabase> NewRegisteringDatabaseAsync(string purpose)
    {
        var probe = await NewDatabaseAsync(purpose);
        await probe.ExecuteAsync(StandInRegistrationSql, Cancellation);

        return probe;
    }

    private Task<ThrowawayDatabase> NewDatabaseAsync(string purpose) =>
        ThrowawayDatabase.CreateAsync(database.AdministratorConnectionString, purpose, Cancellation);
}
