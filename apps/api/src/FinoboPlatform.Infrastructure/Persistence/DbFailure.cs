using FinoboPlatform.Core.Errors;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FinoboPlatform.Infrastructure.Persistence;

/// <summary>
/// What a repository may log about a database failure: SQLSTATE, message and hint only. The accessors
/// are private, so a catch reaches them only through <see cref="Failed"/> or <see cref="Log"/>. See
/// <c>docs/api/reference/data-layer.md</c>.
/// </summary>
internal static class DbFailure
{
    /// <summary>Whether the failure came from the database rather than the code around it.</summary>
    internal static bool Is(Exception failure) => failure is NpgsqlException or DbUpdateException;

    /// <summary>Logs the three whitelisted fields and returns the 500 the client sees.</summary>
    internal static InternalErrorException Failed(
        Exception failure,
        Action<string?, string, string?> log,
        string clientMessage)
    {
        Log(failure, log);

        return new InternalErrorException(clientMessage, failure);
    }

    /// <summary>
    /// Logs the three whitelisted fields and returns them, for the paths that do not end
    /// in a 500: a refused calculator persist and a cache miss.
    /// </summary>
    internal static (string? SqlState, string Message, string? Hint) Log(
        Exception failure,
        Action<string?, string, string?> log)
    {
        var fields = (SqlStateOf(failure), MessageOf(failure), HintOf(failure));
        log(fields.Item1, fields.Item2, fields.Item3);

        return fields;
    }

    // Never expose PostgresException.Detail here: it carries the failing row's values, on these tables a
    // customer's address, income or debt.
    private static string? SqlStateOf(Exception failure) => Postgres(failure)?.SqlState;

    private static string MessageOf(Exception failure) => Postgres(failure)?.MessageText ?? failure.Message;

    private static string? HintOf(Exception failure) => Postgres(failure)?.Hint;

    private static PostgresException? Postgres(Exception failure) =>
        failure as PostgresException ?? failure.InnerException as PostgresException;
}
