using System.Reflection;
using System.Text;
using FinoboPlatform.Infrastructure.Persistence.Rpc;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Persistence.Rpc;

/// <summary>
/// The six reachable Postgres functions run in the scope their EXECUTE grant admits and
/// nowhere else — 12 cases, carried by 6 xunit cases that each assert both halves.
/// Each refusal is asserted by message as well as SQLSTATE — a renamed function
/// answers <c>42883</c>, while a revoked grant, an unscoped statement and a policy refusal all
/// answer <c>42501</c> — and paired with the same call succeeding in the other scope.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class RpcGrantTests(PlatformDatabaseFixture database)
{
    /// <summary>
    /// Every <c>platform</c> function a role may execute, read from the
    /// catalogue rather than counted out of the migration text.
    /// </summary>
    private const string ExecutableFunctionsSql =
        """
        select p.proname::text as "Value"
          from pg_catalog.pg_proc p
          join pg_catalog.pg_namespace n on n.oid = p.pronamespace
         where n.nspname = 'platform'
           and has_function_privilege({0}::name, p.oid, 'execute')
        """;

    /// <summary>
    /// Left on PUBLIC by <c>create function</c>, and harmless: it returns <c>trigger</c>, which
    /// Postgres refuses to call from SQL.
    /// </summary>
    private static readonly string[] TriggerFunctionsWithPublicExecute = ["set_updated_at"];

    /// <summary>
    /// RLS helper granted to <c>authenticated</c> and revoked from <c>public</c> and
    /// <c>anon</c>. Not in <see cref="RpcGrantMatrix"/>: no wrapper binds it.
    /// </summary>
    private const string CurrentHouseholdIdName = "current_household_id";

    public static TheoryData<string> BackendOnlyFunctionNames => new(RpcGrantMatrix.BackendOnly.Keys);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(BackendOnlyFunctionNames))]
    public async Task A_backend_function_runs_as_service_role_and_is_refused_to_authenticated(string function)
    {
        var person = await database.NewPersonAsync(Cancellation);
        var rpc = RpcGrantMatrix.BackendOnly[function];

        await database.RunAsServiceRole(services => rpc.Call(services, person, Cancellation));

        var written = await database.QueryAsServiceRole(
            services => rpc.RowsWritten(services.Context(), person, Cancellation));

        var refusal = await Assert.ThrowsAsync<PostgresException>(() => database.RunAsAuthenticated(
            person.AuthUserId,
            services => rpc.Call(services, person, Cancellation),
            Cancellation));

        Assert.Equal(1, written);
        AssertRefusedByTheExecuteGrant(refusal, function);
    }

    [Fact]
    public async Task append_consent_event_runs_as_authenticated_and_its_grant_admits_service_role_too()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var rpc = RpcGrantMatrix.AppendConsentEvent;

        await database.RunAsAuthenticated(
            person.AuthUserId,
            services => rpc.Call(services, person, Cancellation),
            Cancellation);

        var written = await database.QueryAsServiceRole(
            services => rpc.RowsWritten(services.Context(), person, Cancellation));

        var stopped = await Assert.ThrowsAsync<PostgresException>(() => database.RunAsServiceRole(
            services => rpc.Call(services, person, Cancellation)));

        Assert.Equal(1, written);
        Assert.Equal("28000", stopped.SqlState);
        Assert.Equal("authentication required", stopped.MessageText);
    }

    [Fact]
    public async Task Public_may_execute_no_platform_function_beyond_the_trigger_helper()
    {
        Assert.Equal(TriggerFunctionsWithPublicExecute, await ExecutableByAsync("public"));
    }

    [Fact]
    public async Task Authenticated_may_execute_append_consent_event_and_nothing_else()
    {
        Assert.Equal(
            DocumentedExecutableBy("authenticated").Order(StringComparer.Ordinal),
            await ExecutableByAsync("authenticated"));
    }

    [Fact]
    public void The_matrix_covers_every_function_the_wrappers_call()
    {
        var bound = typeof(OnboardingRpc).Assembly
            .GetTypes()
            .Where(candidate => candidate is { IsClass: true, IsAbstract: false }
                && candidate.Namespace == typeof(OnboardingRpc).Namespace
                && candidate.Name.EndsWith("Rpc", StringComparison.Ordinal))
            .SelectMany(wrapper =>
                wrapper.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Select(method => FunctionNameOf(method.Name))
            .ToHashSet(StringComparer.Ordinal);

        var matrix = RpcGrantMatrix.ReachableFunctionNames.ToHashSet(StringComparer.Ordinal);

        Assert.True(
            bound.SetEquals(matrix),
            $"Called by a wrapper and missing from the matrix: {NamesOrNone(bound.Except(matrix))}. "
            + $"In the matrix and called by no wrapper: {NamesOrNone(matrix.Except(bound))}.");
    }

    /// <summary>
    /// The Postgres name of the function a wrapper method binds: <c>StartOnboardingSession</c> is
    /// <c>start_onboarding_session</c>. The mapping is 1:1 by convention, which is what makes a
    /// wrapper renamed without its matrix entry visible here. A run of capitals does not survive
    /// — <c>SaveOnboardingOTP</c> would derive <c>save_onboarding_o_t_p</c> — so
    /// <c>IssueOnboardingOtp</c> is the naming rule to keep rather than a case to handle.
    /// </summary>
    private static string FunctionNameOf(string methodName)
    {
        var functionName = new StringBuilder(methodName.Length + 8);

        foreach (var character in methodName)
        {
            if (char.IsUpper(character) && functionName.Length > 0)
            {
                functionName.Append('_');
            }

            functionName.Append(char.ToLowerInvariant(character));
        }

        return functionName.ToString();
    }

    private async Task<IReadOnlyList<string>> ExecutableByAsync(string role)
    {
        var executable = await database.QueryAsServiceRole(async services => await services.Context()
            .Database
            .SqlQueryRaw<string>(ExecutableFunctionsSql, role)
            .ToListAsync(Cancellation));

        return [.. executable.Order(StringComparer.Ordinal)];
    }

    /// <summary>
    /// Every <c>platform</c> function <paramref name="role"/> may execute. The two
    /// client roles share the PUBLIC triggers and <c>append_consent_event</c>; only
    /// <c>authenticated</c> may run the household RLS helper.
    /// </summary>
    private static IEnumerable<string> DocumentedExecutableBy(string role)
    {
        var documented = TriggerFunctionsWithPublicExecute.Append(RpcGrantMatrix.AppendConsentEventName);

        return role == "authenticated" ? documented.Append(CurrentHouseholdIdName) : documented;
    }

    /// <summary>
    /// One side of the difference, rendered so an empty side reads as an answer
    /// rather than as a truncated message.
    /// </summary>
    private static string NamesOrNone(IEnumerable<string> names)
    {
        var listed = string.Join(", ", names.Order(StringComparer.Ordinal));

        return listed.Length == 0 ? "none" : listed;
    }

    /// <summary>Asserts the SQLSTATE and the message, which is what names the EXECUTE grant.</summary>
    private static void AssertRefusedByTheExecuteGrant(PostgresException refusal, string function)
    {
        Assert.Equal("42501", refusal.SqlState);
        Assert.Equal($"permission denied for function {function}", refusal.MessageText);
    }
}
