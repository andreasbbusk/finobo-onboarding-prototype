using FinoboPlatform.IntegrationTests.Harness;
using FinoboPlatform.Migrator;
using Npgsql;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Persistence;

/// <summary>
/// The runner against empty databases of its own, the only place the <c>auth</c> schema a
/// deployment gets (<c>auth.uid()</c> alone) runs.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class SchemaRunnerTests(PlatformDatabaseFixture database)
{
    private const string AppliedScriptsSql = "select count(*) from migration.applied_script";

    private const string PlatformTablesSql =
        """
        select count(*) from pg_catalog.pg_class c
          join pg_catalog.pg_namespace n on n.oid = c.relnamespace
         where n.nspname = 'platform' and c.relkind in ('r', 'p')
        """;

    private const string PolicyCountSql =
        """
        select count(*) from pg_catalog.pg_policy p
          join pg_catalog.pg_class c on c.oid = p.polrelid
          join pg_catalog.pg_namespace n on n.oid = c.relnamespace
         where n.nspname = 'platform'
        """;

    private const string IdentityTableSql =
        "select coalesce(to_regclass('auth.users')::text, 'none')";

    private const string PlatformReadersOfTheIdentityTableSql =
        """
        select count(*) from pg_catalog.pg_proc p
          join pg_catalog.pg_namespace n on n.oid = p.pronamespace
         where n.nspname = 'platform' and p.prosrc like '%auth.users%'
        """;

    private const string AnonRoleSql = "select count(*) from pg_catalog.pg_roles where rolname = 'anon'";

    private const string SeededBanksSql = "select count(*) from platform.bank";

    // Complete and started, so a local API offers the stub's times.
    private const string SeededStubConsultantsSql = """
        select count(*) from platform.finobo_consultant
        where id in ('6f1c2a4e-8b3d-4c5a-9e7f-1a2b3c4d5e01', '6f1c2a4e-8b3d-4c5a-9e7f-1a2b3c4d5e02')
          and trim(first_name) <> '' and trim(last_name) <> '' and trim(hubspot_owner_id) <> ''
          and active_from <= current_date and inactive_from is null
        """;

    private const string MagicLinkTokensSql =
        "select count(*) from platform.service_token where purpose = 'magic_link'";

    private const string TokenSecuritySql =
        """
        select format('rls=%s force=%s', c.relrowsecurity, c.relforcerowsecurity)
          from pg_catalog.pg_class c
          join pg_catalog.pg_namespace n on n.oid = c.relnamespace
         where n.nspname = 'platform' and c.relname = 'service_token'
        """;

    private const string RewindTheRevocationFloorScript =
        """
        delete from migration.applied_script where scriptname like '%revocation_floor_and_auth_flow%';
        set role finobo_owner;
        alter table platform.person drop column sessions_valid_from;
        drop table platform.auth_flow;
        alter table platform.service_token
          drop constraint service_token_purpose_chk,
          add constraint service_token_purpose_chk check (purpose in ('magic_link', 'hubspot_sync'));
        """;

    // The shape the script found: the earlier writer, owned by finobo_definer as on a hardened database, and
    // the column and tables the script removes or adds.
    private const string RewindTheRefinancingResultsScript =
        """
        delete from migration.applied_script where scriptname like '%refinancing_calculator_results%';
        drop function platform.create_calculator_run(uuid, text, jsonb, jsonb, jsonb);
        create function platform.create_calculator_run(
          p_person_id uuid, p_calculator_key text, p_input jsonb, p_output jsonb, p_ai_narrative text,
          p_loan_rows jsonb default '[]'::jsonb)
          returns uuid language sql security definer set search_path = '' as $$ select null::uuid $$;
        alter function platform.create_calculator_run(uuid, text, jsonb, jsonb, text, jsonb) owner to finobo_definer;
        set role finobo_owner;
        drop table platform.calculator_result_refinancing;
        alter table platform.calculator_audit add column ai_narrative text;
        create table platform.calculator_result_loan (
          calculator_run_id uuid not null references platform.calculator_run (id) on delete cascade,
          loan_id uuid not null references platform.loan (id) on delete cascade,
          monthly_savings numeric(14, 2) not null);
        grant insert on platform.calculator_result_loan to finobo_definer;
        """;

    // One placeholder run in the shape the script found, as finobo_definer because the backend policy admits it.
    private const string InsertAnEarlierCalculatorRun =
        """
        set role finobo_definer;
        do $$
        declare
          v_person uuid;
          v_loan uuid;
          v_run uuid;
        begin
          insert into platform.person default values returning id into v_person;
          insert into platform.loan (category) values ('banklaan') returning id into v_loan;
          insert into platform.calculator_run (person_id, calculator_key)
          values (v_person, 'onboarding') returning id into v_run;
          insert into platform.calculator_audit (run_id, input, output, ai_narrative)
          values (v_run, '{"propertyValue":3500000}', '{"monthlySavings":900}', 'placeholder');
          insert into platform.calculator_result_loan (calculator_run_id, loan_id, monthly_savings)
          values (v_run, v_loan, 900);
        end
        $$;
        """;

    private const string CalculatorRowsSql =
        """
        set role finobo_definer;
        select (select count(*) from platform.calculator_run) + (select count(*) from platform.calculator_audit);
        """;

    private const string LoanResultTableGoneSql = "select to_regclass('platform.calculator_result_loan') is null";

    private const string EarlierCalculatorRunWriterOwnerSql =
        """
        select pg_catalog.pg_get_userbyid(proowner) from pg_catalog.pg_proc
         where oid = 'platform.create_calculator_run(uuid, text, jsonb, jsonb, text, jsonb)'::regprocedure
        """;

    private const string CalculatorRunWriterOwnerSql =
        """
        select pg_catalog.pg_get_userbyid(proowner) from pg_catalog.pg_proc
         where oid = 'platform.create_calculator_run(uuid, text, jsonb, jsonb, jsonb)'::regprocedure
        """;

    // As finobo_definer, because the backend policy admits it and not the owner.
    private const string InsertAMagicLinkToken =
        """
        set role finobo_definer;
        insert into platform.service_token (name, purpose, token_hash)
        values ('rewound', 'magic_link', repeat('0', 64));
        """;

    private const string GrantedPrincipal = "probe_first_deployment_principal";

    /// <summary>Why the two grant tests stay on the container: Azure rejects a principal that is no Entra identity.</summary>
    private const string PrincipalSkipReason =
        "The server's pgaadauth_create_principal rejects the probe principal's name.";

    /// <summary>Why the anon check stays on the container: a role is dropped only once no database grants it.</summary>
    private const string SharedServerSkipReason =
        "Another database on the external server may still grant anon, which keeps the role.";

    /// <summary>Why the bootstrap's BYPASSRLS strip stays on the container: Azure grants no superuser.</summary>
    private const string SuperuserSkipReason =
        "Needs a login holding BYPASSRLS, which the external server grants no one.";

    private const string PrincipalExistsSql =
        $"select count(*) from pg_catalog.pg_roles where rolname = '{GrantedPrincipal}'";

    private const string GrantedScopesSql =
        $"""
        select count(*) from pg_catalog.pg_auth_members as membership
          join pg_catalog.pg_roles as member on member.oid = membership.member
          join pg_catalog.pg_roles as granted on granted.oid = membership.roleid
         where member.rolname = '{GrantedPrincipal}'
           and granted.rolname in ('authenticated', 'service_role')
           and not membership.inherit_option and membership.set_option
        """;

    private const string HardenedSql =
        """
        select format('rls=%s force=%s owner=%s policies=%s definer=%s',
                 c.relrowsecurity, c.relforcerowsecurity, pg_catalog.pg_get_userbyid(c.relowner),
                 (select count(*) from pg_catalog.pg_policy p where p.polrelid = c.oid),
                 (select pg_catalog.pg_get_userbyid(f.proowner)
                    from pg_catalog.pg_proc f
                    join pg_catalog.pg_namespace fn on fn.oid = f.pronamespace
                   where fn.nspname = 'platform' and f.proname = 'later_reader'))
          from pg_catalog.pg_class c
          join pg_catalog.pg_namespace n on n.oid = c.relnamespace
         where n.nspname = 'platform' and c.relname = 'later_arrival'
        """;

    private const string HardenedRow =
        "rls=t force=t owner=finobo_owner policies=1 definer=finobo_definer";

    private const string UnguardedSql =
        """
        select format('rls=%s force=%s owner=%s policies=%s',
                 c.relrowsecurity, c.relforcerowsecurity, pg_catalog.pg_get_userbyid(c.relowner),
                 (select count(*) from pg_catalog.pg_policy p where p.polrelid = c.oid))
          from pg_catalog.pg_class c
          join pg_catalog.pg_namespace n on n.oid = c.relnamespace
         where n.nspname = 'platform' and c.relname = 'unguarded'
        """;

    private const string ApplicationBypassesSql =
        "select rolbypassrls from pg_catalog.pg_roles where rolname = 'finobo_app'";

    private static readonly MigratorCommand PlainRun = new(SeedDevelopmentData: false, RuntimePrincipal: null);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_clean_install_leaves_the_whole_schema_and_no_identity_table()
    {
        await using var probe = await NewDatabaseAsync("clean");

        var failure = await PlatformSchema.RunAsync(probe.ConnectionString, PlainRun, Cancellation);

        Assert.Null(failure);
        Assert.Equal(23L, await probe.ScalarAsync<long>(PlatformTablesSql, Cancellation));
        Assert.Equal(44L, await probe.ScalarAsync<long>(PolicyCountSql, Cancellation));

        // The scaffold the historical foreign key needs at replay time is removed by the
        // script that drops that key, so a deployment keeps no identity table.
        Assert.Equal("none", await probe.ScalarAsync<string>(IdentityTableSql, Cancellation));
        Assert.Equal(0L, await probe.ScalarAsync<long>(PlatformReadersOfTheIdentityTableSql, Cancellation));

        Assert.Equal(
            Guid.Empty,
            await probe.ScalarAsync<Guid>(
                "select coalesce(auth.uid(), '00000000-0000-0000-0000-000000000000'::uuid)",
                Cancellation));
    }

    [Fact(Skip = SharedServerSkipReason, SkipWhen = nameof(HarnessTarget.IsExternal), SkipType = typeof(HarnessTarget))]
    public async Task A_clean_install_leaves_no_anon_role()
    {
        await using var probe = await NewDatabaseAsync("anon");

        var failure = await PlatformSchema.RunAsync(probe.ConnectionString, PlainRun, Cancellation);

        Assert.Null(failure);
        Assert.Equal(0L, await probe.ScalarAsync<long>(AnonRoleSql, Cancellation));
    }

    [Fact]
    public async Task A_second_run_applies_nothing()
    {
        await using var probe = await NewDatabaseAsync("second");

        await PlatformSchema.RunAsync(probe.ConnectionString, PlainRun, Cancellation);
        var afterFirst = await probe.ScalarAsync<long>(AppliedScriptsSql, Cancellation);

        var failure = await PlatformSchema.RunAsync(probe.ConnectionString, PlainRun, Cancellation);

        Assert.Null(failure);
        Assert.Equal(afterFirst, await probe.ScalarAsync<long>(AppliedScriptsSql, Cancellation));
    }

    [Fact]
    public async Task A_script_that_fails_is_absent_from_the_journal_and_the_run_reports_it()
    {
        await using var probe = await NewDatabaseAsync("failure");

        // So the first schema script fails, not the bootstrap before it.
        await probe.ExecuteAsync("create schema platform", Cancellation);

        var failure = await PlatformSchema.RunAsync(probe.ConnectionString, PlainRun, Cancellation);

        Assert.NotNull(failure);
        Assert.Contains("initial_schema", failure.ErrorScript.Name, StringComparison.Ordinal);
        Assert.Equal(0L, await probe.ScalarAsync<long>(
            $"{AppliedScriptsSql} where scriptname like '%initial_schema%'", Cancellation));

        // The two bootstrap scripts before it did land.
        Assert.Equal(2L, await probe.ScalarAsync<long>(AppliedScriptsSql, Cancellation));
    }

    [Fact]
    public async Task A_table_a_later_script_adds_is_hardened_without_editing_the_hardening_phase()
    {
        await using var probe = await NewDatabaseAsync("later");

        await PlatformSchema.RunAsync(probe.ConnectionString, PlainRun, Cancellation);

        // As finobo_owner, the role a schema script runs as.
        await probe.ExecuteAsync(
            """
            set role finobo_owner;
            create table platform.later_arrival (id uuid primary key);
            create function platform.later_reader() returns int language sql security definer
              as $body$ select count(*)::int from platform.later_arrival $body$;
            """,
            Cancellation);

        var appliedBefore = await probe.ScalarAsync<long>(AppliedScriptsSql, Cancellation);
        var failure = await PlatformSchema.RunAsync(probe.ConnectionString, PlainRun, Cancellation);

        Assert.Null(failure);
        Assert.Equal(HardenedRow, await probe.ScalarAsync<string>(HardenedSql, Cancellation));
        Assert.Equal(appliedBefore, await probe.ScalarAsync<long>(AppliedScriptsSql, Cancellation));
    }

    [Theory]
    [InlineData("alter table platform.goal disable row level security", "row level security")]
    [InlineData("alter table platform.goal no force row level security", "forced row level security")]
    [InlineData("""drop policy "goal: backend full access" on platform.goal""", "the backend policy")]
    [InlineData(
        """
        alter table platform.goal no force row level security;
        drop policy "goal: backend full access" on platform.goal
        """,
        "forced row level security, the backend policy")]
    public async Task Drift_the_hardening_repairs_is_reported_and_a_first_hardening_is_not(
        string drift,
        string missing)
    {
        await using var probe = await NewDatabaseAsync("drift");

        var firstRun = new RecordingUpgradeLog();
        await PlatformSchema.RunAsync(probe.ConnectionString, PlainRun, Cancellation, firstRun);

        await probe.ExecuteAsync($"set role finobo_owner; {drift}", Cancellation);

        var repairRun = new RecordingUpgradeLog();
        await PlatformSchema.RunAsync(probe.ConnectionString, PlainRun, Cancellation, repairRun);

        var settledRun = new RecordingUpgradeLog();
        await PlatformSchema.RunAsync(probe.ConnectionString, PlainRun, Cancellation, settledRun);

        Assert.DoesNotContain(firstRun.Lines, line => line.Contains("has lost", StringComparison.Ordinal));
        Assert.Contains(
            repairRun.Lines,
            line => line.Contains("platform.goal has lost", StringComparison.Ordinal)
                && line.Contains(missing, StringComparison.Ordinal));
        Assert.DoesNotContain(settledRun.Lines, line => line.Contains("has lost", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_invariant_rejects_a_platform_table_that_is_not_under_the_role_model()
    {
        await using var probe = await NewDatabaseAsync("invariant");

        await PlatformSchema.RunAsync(probe.ConnectionString, PlainRun, Cancellation);

        // Owned by the administrator, so the hardening skips it and only the invariant sees it.
        await probe.ExecuteAsync("create table platform.unguarded (id uuid primary key)", Cancellation);

        var failure = await PlatformSchema.RunAsync(probe.ConnectionString, PlainRun, Cancellation);

        Assert.NotNull(failure);

        // The script name matters: a hardening failure on this table would also say "unguarded".
        Assert.Contains("role_model", failure.ErrorScript.Name, StringComparison.Ordinal);
        Assert.Contains("The role model is violated", failure.Error.Message, StringComparison.Ordinal);
        Assert.Contains("unguarded", failure.Error.Message, StringComparison.Ordinal);
        Assert.Equal(
            $"rls=f force=f owner={database.AdministratorLogin} policies=0",
            await probe.ScalarAsync<string>(UnguardedSql, Cancellation));
    }

    [Fact]
    public async Task The_invariant_rejects_a_security_definer_function_the_administrator_owns()
    {
        await using var probe = await NewDatabaseAsync("definer");

        await PlatformSchema.RunAsync(probe.ConnectionString, PlainRun, Cancellation);

        // What a script creates after `reset role`; the hardening re-owns only finobo_owner's functions.
        await probe.ExecuteAsync(
            """
            create function platform.administrator_reader() returns int language sql
              security definer set search_path = '' as $body$ select 1 $body$
            """,
            Cancellation);

        var failure = await PlatformSchema.RunAsync(probe.ConnectionString, PlainRun, Cancellation);

        Assert.NotNull(failure);
        Assert.Contains("role_model", failure.ErrorScript.Name, StringComparison.Ordinal);
        Assert.Contains("The role model is violated", failure.Error.Message, StringComparison.Ordinal);
        Assert.Contains(
            "security definer functions not owned by finobo_definer",
            failure.Error.Message,
            StringComparison.Ordinal);
        Assert.Contains(
            $"platform.administrator_reader() owned by {database.AdministratorLogin}",
            failure.Error.Message,
            StringComparison.Ordinal);
    }

    [Fact(Skip = PrincipalSkipReason, SkipWhen = nameof(HarnessTarget.IsExternal), SkipType = typeof(HarnessTarget))]
    public async Task A_runtime_principal_named_on_the_command_is_granted_by_the_run()
    {
        await using var probe = await NewDatabaseAsync("principal");

        try
        {
            var failure = await PlatformSchema.RunAsync(
                probe.ConnectionString,
                new MigratorCommand(SeedDevelopmentData: false, GrantedPrincipal),
                Cancellation);

            Assert.Null(failure);
            Assert.Equal(2L, await probe.ScalarAsync<long>(GrantedScopesSql, Cancellation));
        }
        finally
        {
            await probe.ExecuteAsync($"drop role if exists {GrantedPrincipal}", Cancellation);
        }
    }

    // Roles are cluster-wide, so a grant issued before the bootstrap would still succeed here; this
    // cannot stand in for a first deployment.
    [Fact(Skip = PrincipalSkipReason, SkipWhen = nameof(HarnessTarget.IsExternal), SkipType = typeof(HarnessTarget))]
    public async Task A_run_that_fails_a_phase_grants_no_principal()
    {
        await using var probe = await NewDatabaseAsync("ordering");
        await probe.ExecuteAsync("create schema platform", Cancellation);

        try
        {
            var failure = await PlatformSchema.RunAsync(
                probe.ConnectionString,
                new MigratorCommand(SeedDevelopmentData: false, GrantedPrincipal),
                Cancellation);

            Assert.NotNull(failure);
            Assert.Equal(0L, await probe.ScalarAsync<long>(PrincipalExistsSql, Cancellation));
        }
        finally
        {
            await probe.ExecuteAsync($"drop role if exists {GrantedPrincipal}", Cancellation);
        }
    }

    // A replay from empty never reaches this: forced RLS makes a script's delete match nothing
    // on an already-hardened database, so a constraint it narrows fails on the surviving row.
    [Fact]
    public async Task A_script_replayed_onto_a_hardened_database_still_narrows_the_token_purposes()
    {
        await using var probe = await NewDatabaseAsync("hardened");
        Assert.Null(await PlatformSchema.RunAsync(probe.ConnectionString, PlainRun, Cancellation));

        await probe.ExecuteAsync(RewindTheRevocationFloorScript, Cancellation);
        await probe.ExecuteAsync(InsertAMagicLinkToken, Cancellation);
        Assert.Equal(1L, await probe.ScalarAsync<long>(MagicLinkTokensSql, Cancellation));

        var failure = await PlatformSchema.RunAsync(probe.ConnectionString, PlainRun, Cancellation);

        Assert.Null(failure);
        Assert.Equal(0L, await probe.ScalarAsync<long>(MagicLinkTokensSql, Cancellation));

        // The rewind restored the old constraint, so this proves the re-run narrowed it.
        var refused = await Assert.ThrowsAsync<PostgresException>(
            () => probe.ExecuteAsync(InsertAMagicLinkToken, Cancellation));

        Assert.Equal("23514", refused.SqlState);
        Assert.Equal("service_token_purpose_chk", refused.ConstraintName);

        // The script's toggle lifts only the owner's exemption; RLS stays enabled.
        Assert.Equal("rls=t force=t", await probe.ScalarAsync<string>(TokenSecuritySql, Cancellation));
    }

    [Fact]
    public async Task The_refinancing_results_script_replays_over_an_earlier_run_and_hands_the_new_writer_to_the_definer()
    {
        await using var probe = await NewDatabaseAsync("refinancing");
        Assert.Null(await PlatformSchema.RunAsync(probe.ConnectionString, PlainRun, Cancellation));

        await probe.ExecuteAsync(RewindTheRefinancingResultsScript, Cancellation);
        await probe.ExecuteAsync(InsertAnEarlierCalculatorRun, Cancellation);
        Assert.Equal("finobo_definer", await probe.ScalarAsync<string>(EarlierCalculatorRunWriterOwnerSql, Cancellation));
        Assert.Equal(2L, await probe.ScalarAsync<long>(CalculatorRowsSql, Cancellation));

        var failure = await PlatformSchema.RunAsync(probe.ConnectionString, PlainRun, Cancellation);

        // The earlier engine's run cannot be recomputed by this one, so the script removes it rather than keeps it.
        Assert.Null(failure?.Error.Message);
        Assert.Equal(0L, await probe.ScalarAsync<long>(CalculatorRowsSql, Cancellation));
        Assert.True(await probe.ScalarAsync<bool>(LoanResultTableGoneSql, Cancellation));
        Assert.Equal("finobo_definer", await probe.ScalarAsync<string>(CalculatorRunWriterOwnerSql, Cancellation));
    }

    [Fact]
    public async Task The_development_seed_is_applied_only_when_it_is_asked_for()
    {
        await using var probe = await NewDatabaseAsync("seed");

        await PlatformSchema.RunAsync(probe.ConnectionString, PlainRun, Cancellation);
        Assert.Equal(0L, await probe.ScalarAsync<long>(SeededBanksSql, Cancellation));
        Assert.Equal(0L, await probe.ScalarAsync<long>(SeededStubConsultantsSql, Cancellation));

        await PlatformSchema.RunAsync(
            probe.ConnectionString,
            new MigratorCommand(SeedDevelopmentData: true, RuntimePrincipal: null),
            Cancellation);

        Assert.True(await probe.ScalarAsync<long>(SeededBanksSql, Cancellation) > 0);
        Assert.Equal(2L, await probe.ScalarAsync<long>(SeededStubConsultantsSql, Cancellation));
    }

    // As a superuser, because the strip only runs for an administrator holding BYPASSRLS; rolled
    // back, because roles are cluster-wide and the rest of the suite connects as finobo_app.
    [Fact(Skip = SuperuserSkipReason, SkipWhen = nameof(HarnessTarget.IsExternal), SkipType = typeof(HarnessTarget))]
    public async Task The_role_bootstrap_strips_bypassrls_from_the_application_role()
    {
        await using var connection = new NpgsqlConnection(database.SuperuserConnectionString);
        await connection.OpenAsync(Cancellation);
        await using var transaction = await connection.BeginTransactionAsync(Cancellation);

        await ExecuteAsync(connection, "alter role finobo_app with bypassrls");
        var before = await ScalarAsync<bool>(connection, ApplicationBypassesSql);

        await ExecuteAsync(connection, await BootstrapScriptAsync("0001_platform_roles.sql"));

        Assert.True(before);
        Assert.False(await ScalarAsync<bool>(connection, ApplicationBypassesSql));
    }

    private static async Task<string> BootstrapScriptAsync(string fileName)
    {
        var name = SchemaScripts.Source.GetManifestResourceNames()
            .Single(resource => SchemaScripts.Bootstrap(resource)
                && resource.EndsWith(fileName, StringComparison.Ordinal));

        await using var stream = SchemaScripts.Source.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"{name} is not embedded.");
        using var reader = new StreamReader(stream);

        return await reader.ReadToEndAsync(Cancellation);
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Cancellation);
    }

    private static async Task<T> ScalarAsync<T>(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);

        return (T)(await command.ExecuteScalarAsync(Cancellation)
            ?? throw new InvalidOperationException($"'{sql}' answered no value."));
    }

    private Task<ThrowawayDatabase> NewDatabaseAsync(string purpose) =>
        ThrowawayDatabase.CreateAsync(database.AdministratorConnectionString, purpose, Cancellation);
}
