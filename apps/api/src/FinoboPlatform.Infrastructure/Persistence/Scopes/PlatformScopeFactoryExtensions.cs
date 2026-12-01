using FinoboPlatform.Core.Errors;

namespace FinoboPlatform.Infrastructure.Persistence.Scopes;

/// <summary>
/// The repository-facing unit of work: open a scope, run the work, commit. The fenced overloads turn
/// a database failure into a sanitized <see cref="InternalErrorException"/> via <see cref="DbFailure"/>;
/// the plain ones are for paths that translate a SQLSTATE or answer an outcome, since the fence
/// catches innermost. See <c>docs/api/reference/rls-scope.md</c>.
/// </summary>
internal static class PlatformScopeFactoryExtensions
{
    /// <summary>One unit of work as the signed-in person, with the database-failure fence.</summary>
    /// <exception cref="InternalErrorException">The work failed in the database.</exception>
    internal static async Task<T> RunAsUserAsync<T>(
        this PlatformScopeFactory scopes,
        Guid authUserId,
        Func<PlatformDbContext, Task<T>> work,
        Action<string?, string, string?> log,
        string clientMessage,
        CancellationToken cancellationToken)
    {
        try
        {
            return await scopes.RunAsUserAsync(authUserId, work, cancellationToken);
        }
        catch (Exception failure) when (DbFailure.Is(failure))
        {
            throw DbFailure.Failed(failure, log, clientMessage);
        }
    }

    /// <summary>One unit of work as the signed-in person.</summary>
    internal static Task<T> RunAsUserAsync<T>(
        this PlatformScopeFactory scopes,
        Guid authUserId,
        Func<PlatformDbContext, Task<T>> work,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(work);

        return RunAsync(
            () => scopes.ForUserAsync(authUserId, cancellationToken),
            work,
            cancellationToken);
    }

    /// <summary>One unit of work as the backend, with the database-failure fence.</summary>
    /// <exception cref="InternalErrorException">The work failed in the database.</exception>
    internal static async Task<T> RunAsBackendAsync<T>(
        this PlatformScopeFactory scopes,
        Func<PlatformDbContext, Task<T>> work,
        Action<string?, string, string?> log,
        string clientMessage,
        CancellationToken cancellationToken)
    {
        try
        {
            return await scopes.RunAsBackendAsync(work, cancellationToken);
        }
        catch (Exception failure) when (DbFailure.Is(failure))
        {
            throw DbFailure.Failed(failure, log, clientMessage);
        }
    }

    /// <summary>One unit of work as the backend.</summary>
    internal static Task<T> RunAsBackendAsync<T>(
        this PlatformScopeFactory scopes,
        Func<PlatformDbContext, Task<T>> work,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(work);

        return RunAsync(
            () => scopes.ForBackendAsync(cancellationToken),
            work,
            cancellationToken);
    }

    /// <summary>One unit of work as the backend that returns nothing.</summary>
    internal static async Task RunAsBackendAsync(
        this PlatformScopeFactory scopes,
        Func<PlatformDbContext, Task> work,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);

        await scopes.RunAsBackendAsync(
                async database =>
                {
                    await work(database);

                    return true;
                },
                cancellationToken);
    }

    // The fenced overloads catch outside this method: the failed transaction must roll back before the
    // failure is judged, and a catch inside would let CompleteAsync commit it.
    private static async Task<T> RunAsync<T>(
        Func<Task<PlatformScope>> open,
        Func<PlatformDbContext, Task<T>> work,
        CancellationToken cancellationToken)
    {
        await using var scope = await open();

        var result = await work(scope.Db);
        await scope.CompleteAsync(cancellationToken);

        return result;
    }
}
