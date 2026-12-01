using System.Data.Common;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.EntityFrameworkCore.Storage;

namespace FinoboPlatform.Infrastructure.Persistence;

/// <summary>
/// The transaction an RLS scope opened on this context, so <see cref="RequireScopeInterceptor"/>
/// compares transaction identity rather than presence. See <c>docs/api/reference/rls-scope.md</c>.
/// </summary>
public partial class PlatformDbContext
{
    /// <summary>The transaction the current scope opened, where one is open.</summary>
    internal DbTransaction? ScopeTransaction { get; private set; }

    /// <summary>Opens the transaction a scope runs in and records it as this context's.</summary>
    internal async Task<IDbContextTransaction> BeginScopeTransactionAsync(
        CancellationToken cancellationToken)
    {
        var transaction = await Database
            .BeginTransactionAsync(cancellationToken);

        ScopeTransaction = transaction.GetDbTransaction();

        return transaction;
    }

    /// <summary>Forgets the scope transaction, once it is no longer open.</summary>
    internal void ClearScopeTransaction() => ScopeTransaction = null;
}
