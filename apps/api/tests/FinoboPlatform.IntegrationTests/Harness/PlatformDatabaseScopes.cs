using FinoboPlatform.Infrastructure.Persistence;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Harness;

/// <summary>
/// Runs a unit of work in one of the two RLS scopes through <see cref="PlatformScopeFactory"/>, as
/// <c>finobo_app</c>, so a helper that forgot its scope fails. Each read takes a fresh context,
/// since the one that wrote would answer from its change tracker.
/// </summary>
internal static class PlatformDatabaseScopes
{
    /// <summary>The ambient run token, so the scope helpers need not thread one through.</summary>
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>The context bound to the given container scope.</summary>
    internal static PlatformDbContext Context(this IServiceProvider services) =>
        services.GetRequiredService<PlatformDbContext>();

    /// <summary>Stages new entities and saves them as <c>service_role</c>.</summary>
    internal static Task AddAsServiceRole(
        this PlatformDatabaseFixture database,
        Action<PlatformDbContext> stage,
        CancellationToken cancellationToken) =>
        database.ModifyAsServiceRole(
            context =>
            {
                stage(context);

                return Task.CompletedTask;
            },
            cancellationToken);

    /// <summary>Reads, changes and saves in one <c>service_role</c> scope, for a row that already exists.</summary>
    internal static Task ModifyAsServiceRole(
        this PlatformDatabaseFixture database,
        Func<PlatformDbContext, Task> change,
        CancellationToken cancellationToken) =>
        database.RunAsServiceRole(async services =>
        {
            var context = services.Context();

            await change(context);
            await context.SaveChangesAsync(cancellationToken);
        });

    /// <summary>
    /// Runs <paramref name="work"/> as <c>service_role</c>, completing the scope only after it returns,
    /// so an assertion that throws mid-scope rolls back rather than leaving half a write.
    /// </summary>
    internal static async Task<T> QueryAsServiceRole<T>(
        this PlatformDatabaseFixture database,
        Func<IServiceProvider, Task<T>> work)
    {
        await using var services = database.Scope();
        await using var scope = await services.ServiceProvider
            .Scopes()
            .ForBackendAsync(Cancellation);

        var result = await work(services.ServiceProvider);
        await scope.CompleteAsync(Cancellation);

        return result;
    }

    /// <summary><see cref="QueryAsServiceRole{T}"/> for work that returns nothing.</summary>
    internal static Task RunAsServiceRole(
        this PlatformDatabaseFixture database,
        Func<IServiceProvider, Task> work) =>
        database.QueryAsServiceRole(async services =>
        {
            await work(services);

            return true;
        });

    /// <summary>
    /// Runs <paramref name="work"/> as <c>authenticated</c> for <paramref name="authUserId"/>, so every
    /// policy and column grant applies; completed as <see cref="QueryAsServiceRole{T}"/> is.
    /// </summary>
    internal static async Task<T> QueryAsAuthenticated<T>(
        this PlatformDatabaseFixture database,
        Guid authUserId,
        Func<IServiceProvider, Task<T>> work,
        CancellationToken cancellationToken)
    {
        await using var services = database.Scope();
        await using var scope = await services.ServiceProvider
            .Scopes()
            .ForUserAsync(authUserId, cancellationToken);

        var result = await work(services.ServiceProvider);
        await scope.CompleteAsync(cancellationToken);

        return result;
    }

    /// <summary><see cref="QueryAsAuthenticated{T}"/> for work that returns nothing.</summary>
    internal static Task RunAsAuthenticated(
        this PlatformDatabaseFixture database,
        Guid authUserId,
        Func<IServiceProvider, Task> work,
        CancellationToken cancellationToken) =>
        database.QueryAsAuthenticated(
            authUserId,
            async services =>
            {
                await work(services);

                return true;
            },
            cancellationToken);

    /// <summary>The production scope factory, which is the only way into either RLS role.</summary>
    internal static PlatformScopeFactory Scopes(this IServiceProvider services) =>
        services.GetRequiredService<PlatformScopeFactory>();
}
