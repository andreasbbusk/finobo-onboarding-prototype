using Npgsql;

namespace FinoboPlatform.Infrastructure.Persistence;

/// <summary>SQLSTATE codes a repository classifies, and whether a failure carries one.</summary>
internal static class SqlState
{
    /// <summary>Postgres <c>check_violation</c>.</summary>
    internal const string CheckViolation = "23514";

    /// <summary>Postgres <c>unique_violation</c>.</summary>
    internal const string UniqueViolation = "23505";

    /// <summary>Postgres <c>insufficient_privilege</c>.</summary>
    internal const string InsufficientPrivilege = "42501";

    /// <summary>Whether the failure, or the one a save wrapped, carries this SQLSTATE.</summary>
    internal static bool Is(Exception failure, string sqlState) =>
        Postgres(failure)?.SqlState == sqlState;

    /// <summary>Whether that failure carries this SQLSTATE for this constraint.</summary>
    internal static bool Is(Exception failure, string sqlState, string constraintName)
    {
        var postgres = Postgres(failure);

        return postgres?.SqlState == sqlState && postgres.ConstraintName == constraintName;
    }

    private static PostgresException? Postgres(Exception failure) =>
        failure as PostgresException ?? failure.InnerException as PostgresException;
}
