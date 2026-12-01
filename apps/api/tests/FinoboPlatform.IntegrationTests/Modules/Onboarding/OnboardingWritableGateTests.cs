using FinoboPlatform.IntegrationTests.Harness;
using FinoboPlatform.IntegrationTests.Persistence.Rpc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Modules.Onboarding;

/// <summary><c>platform.assert_onboarding_person_writable</c>: completing onboarding closes the write window (D127).</summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class OnboardingWritableGateTests(PlatformDatabaseFixture database)
{
    /// <summary>Which functions call the gate, read from <c>prosrc</c> because a plpgsql body is opaque to <c>pg_depend</c>.</summary>
    private const string FunctionsCallingTheGateSql =
        """
        select p.proname::text as "Value"
          from pg_catalog.pg_proc p
          join pg_catalog.pg_namespace n on n.oid = p.pronamespace
         where n.nspname = 'platform'
           and p.prosrc like '%assert_onboarding_person_writable%'
        """;

    private const string GateRefusal = "person is not writable for onboarding";

    /// <summary>The one onboarding function that skips the gate, and so the control against a subject that broke.</summary>
    private const string UngatedFunction = "create_calculator_run";

    /// <summary>The four gated functions, named rather than derived so a changed gate call fails a test.</summary>
    private static readonly string[] GatedFunctions =
    [
        "save_contact_with_consents",
        "save_onboarding_goals",
        "save_onboarding_loans",
        "start_onboarding_session",
    ];

    public static TheoryData<string> GatedFunctionNames => new(GatedFunctions);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(GatedFunctionNames))]
    public async Task A_gated_function_writes_until_onboarding_completes_and_is_refused_after(string function)
    {
        var person = await database.NewPersonAsync(Cancellation);
        var rpc = RpcGrantMatrix.BackendOnly[function];

        await database.RunAsServiceRole(services => rpc.Call(services, person, Cancellation));
        var written = await database.QueryAsServiceRole(
            services => rpc.RowsWritten(services.Context(), person, Cancellation));

        await database.CompleteOnboardingAsync(person.PersonId, Cancellation);

        var refusal = await Assert.ThrowsAsync<PostgresException>(() => database.RunAsServiceRole(
            services => rpc.Call(services, person, Cancellation)));

        Assert.Equal(1, written);
        AssertRefusedByTheGate(refusal);
    }

    [Fact]
    public async Task Completed_onboarding_refuses_a_gated_function_and_leaves_the_ungated_one_working()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var ungated = RpcGrantMatrix.BackendOnly[UngatedFunction];
        var gated = RpcGrantMatrix.BackendOnly["save_onboarding_goals"];

        await database.CompleteOnboardingAsync(person.PersonId, Cancellation);
        await database.RunAsServiceRole(services => ungated.Call(services, person, Cancellation));

        var written = await database.QueryAsServiceRole(
            services => ungated.RowsWritten(services.Context(), person, Cancellation));

        var refusal = await Assert.ThrowsAsync<PostgresException>(() => database.RunAsServiceRole(
            services => gated.Call(services, person, Cancellation)));

        Assert.Equal(1, written);
        AssertRefusedByTheGate(refusal);
    }

    [Fact]
    public async Task A_person_whose_account_was_detached_stays_writable_until_onboarding_completes()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var rpc = RpcGrantMatrix.BackendOnly["save_onboarding_goals"];

        await database.UnlinkAsync(person.AuthUserId, Cancellation);

        var orphaned = await database.QueryAsServiceRole(services => services.Context().People
            .AsNoTracking()
            .CountAsync(row => row.Id == person.PersonId && row.AuthUserId == null, Cancellation));

        await database.RunAsServiceRole(services => rpc.Call(services, person, Cancellation));
        var written = await database.QueryAsServiceRole(
            services => rpc.RowsWritten(services.Context(), person, Cancellation));

        await database.CompleteOnboardingAsync(person.PersonId, Cancellation);

        var refusal = await Assert.ThrowsAsync<PostgresException>(() => database.RunAsServiceRole(
            services => rpc.Call(services, person, Cancellation)));

        Assert.Equal(1, orphaned);
        Assert.Equal(1, written);
        AssertRefusedByTheGate(refusal);
    }

    [Fact]
    public async Task The_gate_reads_the_completion_stamp_and_not_the_phone_confirmation()
    {
        var person = await database.NewPersonAsync(Cancellation);
        var rpc = RpcGrantMatrix.BackendOnly["save_onboarding_goals"];

        await database.ConfirmPhoneAsync(person.PersonId, Cancellation);
        await database.RunAsServiceRole(services => rpc.Call(services, person, Cancellation));

        var written = await database.QueryAsServiceRole(
            services => rpc.RowsWritten(services.Context(), person, Cancellation));

        Assert.Equal(1, written);
    }

    [Theory]
    [MemberData(nameof(GatedFunctionNames))]
    public async Task An_unknown_person_is_refused_by_the_gate(string function)
    {
        var stranger = new PlatformPerson(Guid.NewGuid(), Guid.NewGuid());
        var rpc = RpcGrantMatrix.BackendOnly[function];

        var refusal = await Assert.ThrowsAsync<PostgresException>(() => database.RunAsServiceRole(
            services => rpc.Call(services, stranger, Cancellation)));

        AssertRefusedByTheGate(refusal);
    }

    [Fact]
    public async Task Exactly_the_four_onboarding_write_functions_call_the_gate()
    {
        var callers = await database.QueryAsServiceRole(async services => await services.Context()
            .Database
            .SqlQueryRaw<string>(FunctionsCallingTheGateSql)
            .ToListAsync(Cancellation));

        Assert.Equal(GatedFunctions, callers.Order(StringComparer.Ordinal));
        Assert.DoesNotContain(UngatedFunction, callers);
    }

    /// <summary>Asserts the SQLSTATE and the message, which is the only thing that names the gate.</summary>
    private static void AssertRefusedByTheGate(PostgresException refusal)
    {
        Assert.Equal("42501", refusal.SqlState);
        Assert.Equal(GateRefusal, refusal.MessageText);
    }
}
