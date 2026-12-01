using Microsoft.EntityFrameworkCore.Storage;

namespace FinoboPlatform.Infrastructure.Persistence.Scopes;

/// <summary>
/// One unit of work, one transaction, one RLS scope, created only through
/// <see cref="PlatformScopeFactory"/>. See <c>docs/api/reference/rls-scope.md</c>.
/// </summary>
public sealed class PlatformScope : IAsyncDisposable
{
    private readonly IDbContextTransaction _transaction;
    private bool _completed;
    private bool _disposed;

    /// <summary>Takes ownership of a transaction the factory has already entered.</summary>
    internal PlatformScope(PlatformDbContext db, IDbContextTransaction transaction)
    {
        Db = db;
        _transaction = transaction;
    }

    /// <summary>
    /// The context this scope's work runs through — the same scoped instance the container
    /// hands out, so a collaborator from the same DI scope is inside this RLS scope too.
    /// </summary>
    public PlatformDbContext Db { get; }

    /// <summary>Commits the work, which also rolls the role and the claims off the connection.</summary>
    public async Task CompleteAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        // Before the await: once COMMIT is issued the transaction is over either way, and a rollback would
        // throw "has completed" from the caller's `await using`, hiding the real PostgresException.
        _completed = true;

        await _transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// Rolls back unless <see cref="CompleteAsync"/> committed, and is safe to call twice.
    /// Allowed to throw: a swallowed rollback failure hides a connection in an unknown state.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        try
        {
            if (!_completed)
            {
                await _transaction.RollbackAsync();
            }
        }
        finally
        {
            // Cleared before the dispose: Npgsql reuses the NpgsqlTransaction instance, so a stale record could
            // become reference-equal to a later role-less EF transaction.
            Db.ClearScopeTransaction();
            await _transaction.DisposeAsync();
        }
    }
}
