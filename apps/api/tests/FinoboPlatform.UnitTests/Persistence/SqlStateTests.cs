using FinoboPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace FinoboPlatform.UnitTests.Persistence;

public sealed class SqlStateTests
{
    [Fact]
    public void Matches_a_check_violation_at_either_level()
    {
        var refusal = CheckViolation();
        var wrapped = new DbUpdateException("An error occurred while saving.", refusal);

        Assert.True(SqlState.Is(refusal, SqlState.CheckViolation));
        Assert.True(SqlState.Is(wrapped, SqlState.CheckViolation));
    }

    [Fact]
    public void Matches_a_named_constraint_at_either_level_and_rejects_another_name()
    {
        var refusal = Named(SqlState.UniqueViolation, "person_email_unique_idx");
        var wrapped = new DbUpdateException("An error occurred while saving.", refusal);

        Assert.True(SqlState.Is(refusal, SqlState.UniqueViolation));
        Assert.True(SqlState.Is(wrapped, SqlState.UniqueViolation, "person_email_unique_idx"));
        Assert.False(SqlState.Is(refusal, SqlState.UniqueViolation, "economy_net_within_gross"));
        Assert.False(SqlState.Is(
            Named(SqlState.CheckViolation, "person_email_unique_idx"),
            SqlState.UniqueViolation,
            "person_email_unique_idx"));
    }

    [Fact]
    public void Does_not_match_a_different_code_or_a_failure_that_never_reached_the_server()
    {
        Assert.False(SqlState.Is(CheckViolation(), SqlState.InsufficientPrivilege));
        Assert.False(SqlState.Is(new NpgsqlException("Failed to connect"), SqlState.CheckViolation));
        Assert.False(SqlState.Is(new InvalidOperationException("a bug in the repository"), SqlState.CheckViolation));
    }

    private static PostgresException CheckViolation() =>
        new("new row violates check constraint", "ERROR", "ERROR", SqlState.CheckViolation);

    private static PostgresException Named(string sqlState, string constraintName) =>
        new(
            "constraint refused the row",
            "ERROR",
            "ERROR",
            sqlState,
            detail: "",
            hint: "",
            position: 0,
            internalPosition: 0,
            internalQuery: "",
            where: "",
            schemaName: "",
            tableName: "",
            columnName: "",
            dataTypeName: "",
            constraintName: constraintName,
            file: "",
            line: "",
            routine: "");
}
