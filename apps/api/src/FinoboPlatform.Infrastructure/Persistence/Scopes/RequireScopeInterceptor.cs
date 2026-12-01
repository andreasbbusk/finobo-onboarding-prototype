using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace FinoboPlatform.Infrastructure.Persistence.Scopes;

/// <summary>
/// Development tripwire for a query outside a <see cref="PlatformScope"/>. The database is the defence;
/// this names the SQL a bare <c>42501</c> would hide. See <c>docs/api/reference/rls-scope.md</c>.
/// </summary>
internal sealed class RequireScopeInterceptor : DbCommandInterceptor
{
    /// <summary>Refuses a reader outside a scope.</summary>
    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result)
    {
        RequireScope(command, eventData);

        return base.ReaderExecuting(command, eventData, result);
    }

    /// <summary>Refuses a non-query outside a scope.</summary>
    public override InterceptionResult<int> NonQueryExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result)
    {
        RequireScope(command, eventData);

        return base.NonQueryExecuting(command, eventData, result);
    }

    /// <summary>Refuses a scalar outside a scope.</summary>
    public override InterceptionResult<object> ScalarExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<object> result)
    {
        RequireScope(command, eventData);

        return base.ScalarExecuting(command, eventData, result);
    }

    /// <summary>Refuses an async reader outside a scope.</summary>
    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        RequireScope(command, eventData);

        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }

    /// <summary>Refuses an async non-query outside a scope.</summary>
    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        RequireScope(command, eventData);

        return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
    }

    /// <summary>Refuses an async scalar outside a scope.</summary>
    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<object> result,
        CancellationToken cancellationToken = default)
    {
        RequireScope(command, eventData);

        return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
    }

    // A multi-statement SaveChanges opens its own role-less transaction, so the check must match the
    // specific transaction rather than merely confirm that one exists.
    private static void RequireScope(DbCommand command, CommandEventData eventData)
    {
        if (eventData.Context is PlatformDbContext db
            && db.ScopeTransaction is not null
            && ReferenceEquals(command.Transaction, db.ScopeTransaction))
        {
            return;
        }

        throw new InvalidOperationException(
            "This command is running outside a PlatformScope, so it carries no role and no " +
            "request claims and Postgres will refuse it with 42501. " +
            (command.Transaction is null
                ? "It has no transaction at all. "
                : "It does have a transaction, but not the scope's — EF Core opens one of its " +
                  "own for a multi-statement SaveChanges, and that one sets no role. ") +
            $"Open a scope with {nameof(PlatformScopeFactory)}." +
            $"{nameof(PlatformScopeFactory.ForUserAsync)} or " +
            $"{nameof(PlatformScopeFactory.ForBackendAsync)} first. The command was: " +
            command.CommandText);
    }
}
