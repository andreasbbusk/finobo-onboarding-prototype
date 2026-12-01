using FinoboPlatform.Infrastructure.Persistence;
using FinoboPlatform.Infrastructure.Persistence.Connection;
using FinoboPlatform.Infrastructure.Persistence.Entities;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Persistence;

/// <summary>
/// The RLS mechanism against a real database: a scope grants exactly what it should, forgetting one
/// fails, and nothing survives onto the connection's next borrower. Each assertion fails if the
/// mechanism is removed, since otherwise every test passes while every user reads every row.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class PlatformScopeTests(PlatformDatabaseFixture database)
{
    private const string CurrentUserSql = """select current_user::text as "Value" """;

    private const string LeftoverClaimsSql =
        """select current_setting('request.jwt.claims', true) as "Value" """;

    private const string BackendProcessIdSql = """select pg_backend_pid() as "Value" """;

    private const string AuthUidSql = """select auth.uid()::text as "Value" """;

    /// <summary>
    /// Names this test's own connector pool, and reaches Postgres as <c>application_name</c>, so
    /// a connection it leaves behind is identifiable in <c>pg_stat_activity</c>.
    /// </summary>
    private const string PrivatePoolName = "finobo-t3b-pooled-connection";

    /// <summary>
    /// A unique violation Postgres can only see at COMMIT, which is the cheapest way to make a
    /// commit fail on demand. The temporary table goes away with the transaction that failed.
    /// </summary>
    private const string DeferredDuplicateSql =
        """
        create temporary table scope_commit_probe (
          id integer primary key deferrable initially deferred
        ) on commit drop;
        insert into scope_commit_probe values (1), (1);
        """;

    /// <summary>
    /// One row per membership, rendered as text so one assertion states the whole expectation:
    /// the login may <c>SET ROLE</c> to each of them and inherits neither.
    /// </summary>
    // session_user rather than finobo_app: an external run connects as the runtime principal,
    // which holds the scope roles itself rather than through finobo_app.
    private const string MembershipsSql =
        """
        select granted.rolname || ' inherit=' || membership.inherit_option
               || ' set=' || membership.set_option as "Value"
          from pg_catalog.pg_auth_members as membership
          join pg_catalog.pg_roles as member on member.oid = membership.member
          join pg_catalog.pg_roles as granted on granted.oid = membership.roleid
         where member.rolname = session_user
         order by granted.rolname
        """;

    private const string RoleAttributesSql =
        """
        select 'login=' || rolcanlogin || ' inherit=' || rolinherit
               || ' superuser=' || rolsuper || ' bypassrls=' || rolbypassrls as "Value"
          from pg_catalog.pg_roles
         where rolname = session_user
        """;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_query_without_a_scope_is_refused_by_the_database()
    {
        await using var services = database.Scope();

        var refusal = await Assert.ThrowsAsync<PostgresException>(() =>
            services.ServiceProvider.Context().People.AsNoTracking().ToListAsync(Cancellation));

        Assert.Equal("42501", refusal.SqlState);
    }

    [Fact]
    public async Task A_user_scope_sees_its_own_row_and_none_of_another_subjects()
    {
        // Both subjects belong to this test, so the count below is evidence of the policy
        // rather than of fixture order.
        var subject = await database.NewPersonAsync(Cancellation);
        var other = await database.NewPersonAsync(Cancellation);

        var visible = await database.QueryAsAuthenticated(
            subject.AuthUserId,
            services => services.Context().People
                .AsNoTracking()
                .Select(person => person.Id)
                .ToListAsync(Cancellation),
            Cancellation);

        Assert.Equal(subject.PersonId, Assert.Single(visible));
        Assert.DoesNotContain(other.PersonId, visible);
    }

    [Fact]
    public async Task The_role_and_the_claims_roll_back_when_the_scope_commits()
    {
        var subject = await database.NewPersonAsync(Cancellation);

        await using var services = database.Scope();
        var context = services.ServiceProvider.Context();

        // Held open across the scope: otherwise the pool's DISCARD ALL wipes the session, and every
        // assertion below would pass for a session-level SET too.
        await context.Database.OpenConnectionAsync(Cancellation);

        await using (var scope = await services.ServiceProvider.Scopes().ForUserAsync(subject.AuthUserId, Cancellation))
        {
            Assert.Equal("authenticated", await Text(context, CurrentUserSql));

            await scope.CompleteAsync(Cancellation);
        }

        Assert.Equal(database.ApplicationLogin, await Text(context, CurrentUserSql));
        Assert.Equal(string.Empty, await Text(context, LeftoverClaimsSql));

        var refusal = await Assert.ThrowsAsync<PostgresException>(() =>
            context.People.AsNoTracking().ToListAsync(Cancellation));

        Assert.Equal("42501", refusal.SqlState);

        await context.Database.CloseConnectionAsync();
    }

    [Fact]
    public async Task The_same_pooled_connection_is_back_to_failing_closed_after_a_scope()
    {
        var subject = await database.NewPersonAsync(Cancellation);

        await using var provider = PrivatePoolProvider();
        var scopedBackend = await ScopedBackendAsync(provider, subject.AuthUserId);

        await using var services = provider.CreateAsyncScope();
        var context = services.ServiceProvider.Context();

        // pg_backend_pid() answers outside a scope, which proves the pooled connection is the one the
        // scope ran on rather than one that was never scoped.
        Assert.Equal(scopedBackend, await Number(context, BackendProcessIdSql));

        var refusal = await Assert.ThrowsAsync<PostgresException>(() =>
            context.People.AsNoTracking().ToListAsync(Cancellation));

        Assert.Equal("42501", refusal.SqlState);
    }

    [Fact]
    public async Task A_backend_scope_reaches_both_subjects_and_the_service_role_tables()
    {
        var subject = await database.NewPersonAsync(Cancellation);
        var other = await database.NewPersonAsync(Cancellation);

        var reached = await database.QueryAsServiceRole(async services =>
        {
            var context = services.Context();
            var people = await context.People
                .AsNoTracking()
                .CountAsync(person => person.Id == subject.PersonId || person.Id == other.PersonId, Cancellation);

            // platform.service_token has RLS on, no policy and no grant to
            // `authenticated`: it is reachable only from this scope.
            await context.ServiceTokens.AsNoTracking().ToListAsync(Cancellation);

            return people;
        });

        Assert.Equal(2, reached);
    }

    [Fact]
    public async Task A_backend_scope_carries_no_identity_from_the_scope_before_it()
    {
        var subject = await database.NewPersonAsync(Cancellation);

        await using var services = database.Scope();
        var context = services.ServiceProvider.Context();
        await context.Database.OpenConnectionAsync(Cancellation);

        await using (var user = await services.ServiceProvider.Scopes().ForUserAsync(subject.AuthUserId, Cancellation))
        {
            Assert.Equal(subject.AuthUserId.ToString(), await Text(context, AuthUidSql));

            await user.CompleteAsync(Cancellation);
        }

        await using (var backend = await services.ServiceProvider.Scopes().ForBackendAsync(Cancellation))
        {
            Assert.Null(await Text(context, AuthUidSql));

            await backend.CompleteAsync(Cancellation);
        }

        await context.Database.CloseConnectionAsync();
    }

    [Fact]
    public async Task A_user_scope_cannot_reach_a_service_role_table()
    {
        var subject = await database.NewPersonAsync(Cancellation);

        var refusal = await Assert.ThrowsAsync<PostgresException>(() =>
            database.QueryAsAuthenticated(
                subject.AuthUserId,
                services => services.Context().ServiceTokens.AsNoTracking().ToListAsync(Cancellation),
                Cancellation));

        Assert.Equal("42501", refusal.SqlState);
    }

    [Fact]
    public async Task The_application_login_may_assume_its_roles_and_inherits_neither()
    {
        var memberships = await database.QueryAsServiceRole(
            services => Texts(services.Context(), MembershipsSql));

        Assert.Equal(
            ["authenticated inherit=false set=true", "service_role inherit=false set=true"],
            memberships);
    }

    [Fact]
    public async Task The_application_login_is_a_plain_login_role()
    {
        var attributes = await database.QueryAsServiceRole(
            services => Text(services.Context(), RoleAttributesSql));

        Assert.Equal("login=true inherit=false superuser=false bypassrls=false", attributes);
    }

    [Fact]
    public async Task The_tripwire_refuses_a_query_outside_a_scope()
    {
        await using var services = database.ArmedScope();

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            services.ServiceProvider.Context().People.AsNoTracking().ToListAsync(Cancellation));

        Assert.Contains("outside a PlatformScope", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("platform.person", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_tripwire_lets_a_scoped_query_through()
    {
        var subject = await database.NewPersonAsync(Cancellation);

        await using var services = database.ArmedScope();
        await using var scope = await services.ServiceProvider
            .Scopes()
            .ForUserAsync(subject.AuthUserId, Cancellation);

        var visible = await scope.Db.People
            .AsNoTracking()
            .Select(person => person.Id)
            .ToListAsync(Cancellation);

        await scope.CompleteAsync(Cancellation);

        Assert.Equal(subject.PersonId, Assert.Single(visible));
    }

    [Fact]
    public async Task The_tripwire_refuses_a_query_in_a_transaction_that_is_not_the_scopes()
    {
        await using var services = database.ArmedScope();
        var context = services.ServiceProvider.Context();

        await using var unscoped = await context.Database.BeginTransactionAsync(Cancellation);

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            context.People.AsNoTracking().ToListAsync(Cancellation));

        Assert.Contains("not the scope's", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_tripwire_refuses_a_multi_statement_write_outside_a_scope()
    {
        await using var services = database.ArmedScope();
        var context = services.ServiceProvider.Context();

        var property = NewProperty();
        context.Properties.Add(property);
        context.PropertyValues.Add(new PropertyValue
        {
            Property = property,
            Value = 2_000_000m,
            Source = "avm",
        });

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync(Cancellation));

        // EF wraps what the batch threw, so the tripwire's message is the inner one; firing on the
        // first command proves EF had already opened a transaction of its own.
        var refusal = Assert.IsType<InvalidOperationException>(failure.InnerException);
        Assert.Contains("not the scope's", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_scope_that_is_not_completed_rolls_its_writes_back()
    {
        var name = $"uncompleted-{Guid.NewGuid():N}";

        await using var services = database.Scope();
        await using (var scope = await services.ServiceProvider.Scopes().ForBackendAsync(Cancellation))
        {
            scope.Db.ServiceTokens.Add(new ServiceToken
            {
                Name = name,
                Purpose = "hubspot_sync",
                TokenHash = $"{Guid.NewGuid():N}{Guid.NewGuid():N}",
            });

            await scope.Db.SaveChangesAsync(Cancellation);

            // Deliberately no CompleteAsync. Leaving the scope has to undo this.
        }

        var survivors = await database.QueryAsServiceRole(
            provider => provider.Context().ServiceTokens
                .AsNoTracking()
                .CountAsync(token => token.Name == name, Cancellation));

        Assert.Equal(0, survivors);
    }

    [Fact]
    public async Task Disposing_an_uncompleted_scope_twice_leaves_the_context_usable()
    {
        await using var services = database.Scope();
        var scope = await services.ServiceProvider.Scopes().ForBackendAsync(Cancellation);

        await scope.DisposeAsync();
        await scope.DisposeAsync();

        await using var next = await services.ServiceProvider.Scopes().ForBackendAsync(Cancellation);
        await next.CompleteAsync(Cancellation);
    }

    [Fact]
    public async Task A_commit_that_fails_at_the_server_surfaces_the_database_error()
    {
        await using var services = database.Scope();

        var failure = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var scope = await services.ServiceProvider
                .Scopes()
                .ForBackendAsync(Cancellation);

            await scope.Db.Database.ExecuteSqlRawAsync(DeferredDuplicateSql, Cancellation);
            await scope.CompleteAsync(Cancellation);
        });

        Assert.Equal("23505", failure.SqlState);
    }

    /// <summary>
    /// A provider on a connector pool of this test's own: Npgsql keys pools by connection string, so the
    /// distinct <c>application_name</c> does it. A pool size cannot, as
    /// <see cref="PlatformConnection.SessionMode"/> sets the bounds.
    /// </summary>
    private ServiceProvider PrivatePoolProvider() =>
        PlatformDatabaseFixture.BuildProvider(
            new NpgsqlConnectionStringBuilder(database.ApplicationConnectionString)
            {
                ApplicationName = PrivatePoolName,
            }.ConnectionString,
            ScopeTripwire.Disarmed);

    /// <summary>
    /// Runs one user scope to completion and reports the backend it ran on, so
    /// the connection is back in the pool by the time the caller borrows again.
    /// </summary>
    private static async Task<int> ScopedBackendAsync(IServiceProvider provider, Guid authUserId)
    {
        await using var services = provider.CreateAsyncScope();
        await using var scope = await services.ServiceProvider
            .Scopes()
            .ForUserAsync(authUserId, Cancellation);

        // Without this the 42501 the caller asserts is the whole evidence, and a
        // scope that never set a role produces it too.
        Assert.Equal("authenticated", await Text(scope.Db, CurrentUserSql));

        var backend = await Number(scope.Db, BackendProcessIdSql);
        await scope.CompleteAsync(Cancellation);

        return backend;
    }

    private static Property NewProperty() => new()
    {
        Address = $"Tripwirevej {Guid.NewGuid():N}",
        ZipCode = 8000,
        City = "Aarhus",
        PropertyType = "villa",
        SquareMeters = 96,
    };

    private static Task<string?> Text(PlatformDbContext context, string sql) =>
        context.Database.SqlQueryRaw<string?>(sql).SingleAsync(Cancellation);

    private static async Task<IReadOnlyList<string>> Texts(PlatformDbContext context, string sql) =>
        await context.Database.SqlQueryRaw<string>(sql).ToListAsync(Cancellation);

    private static Task<int> Number(PlatformDbContext context, string sql) =>
        context.Database.SqlQueryRaw<int>(sql).SingleAsync(Cancellation);
}
