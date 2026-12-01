using FinoboPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace FinoboPlatform.UnitTests.Persistence;

/// <summary>
/// What a repository may log about a database failure. Never <c>Detail</c>: Postgres puts row
/// values there, and log lines, unlike Sentry payloads, are not redacted.
/// </summary>
public sealed class DbFailureTests
{
    private const string RowValues = "Failing row contains (secret-financial-figures)";

    private const string ClientMessage = "could not save the onboarding";

    [Fact]
    public void Logs_the_three_whitelisted_fields_of_a_refusal()
    {
        var logged = Logged(Refused());

        Assert.Equal("42501", logged.SqlState);
        Assert.Equal("permission denied for function save_onboarding_goals", logged.Message);
        Assert.Equal("check the grant", logged.Hint);
    }

    [Fact]
    public void Never_logs_the_row_values_postgres_put_in_detail()
    {
        var refusal = Refused();
        var logged = Logged(refusal);

        Assert.Equal(RowValues, refusal.Detail);
        Assert.DoesNotContain(RowValues, $"{logged.SqlState} {logged.Message} {logged.Hint}", StringComparison.Ordinal);
    }

    [Fact]
    public void Reads_a_refusal_a_save_wrapped()
    {
        var logged = Logged(new DbUpdateException("An error occurred while saving.", Refused()));

        Assert.Equal("42501", logged.SqlState);
        Assert.Equal("permission denied for function save_onboarding_goals", logged.Message);
    }

    [Fact]
    public void Falls_back_to_the_exception_message_where_no_statement_was_sent()
    {
        var logged = Logged(new NpgsqlException("Failed to connect"));

        Assert.Null(logged.SqlState);
        Assert.Equal("Failed to connect", logged.Message);
        Assert.Null(logged.Hint);
    }

    [Fact]
    public void Failed_logs_and_returns_the_client_500_with_the_cause()
    {
        var refusal = Refused();
        string? loggedSqlState = null;

        var thrown = DbFailure.Failed(refusal, (sqlState, _, _) => loggedSqlState = sqlState, ClientMessage);

        Assert.Equal("42501", loggedSqlState);
        Assert.Equal(ClientMessage, thrown.Message);
        Assert.Same(refusal, thrown.InnerException);
    }

    [Fact]
    public void Recognises_the_driver_and_the_unit_of_work_but_not_the_code_around_them()
    {
        Assert.True(DbFailure.Is(Refused()));
        Assert.True(DbFailure.Is(new DbUpdateException("wrapped", Refused())));
        Assert.True(DbFailure.Is(new NpgsqlException("Failed to connect")));
        Assert.False(DbFailure.Is(new InvalidOperationException("a bug in the repository")));
    }

    /// <summary>What reached the log callback, which <c>Log</c> also returns.</summary>
    private static (string? SqlState, string Message, string? Hint) Logged(Exception failure)
    {
        (string? SqlState, string Message, string? Hint)? logged = null;

        var returned = DbFailure.Log(failure, (sqlState, message, hint) => logged = (sqlState, message, hint));

        Assert.Equal(returned, logged);

        return returned;
    }

    private static PostgresException Refused() =>
        new(
            "permission denied for function save_onboarding_goals",
            "ERROR",
            "ERROR",
            "42501",
            detail: RowValues,
            hint: "check the grant");
}
