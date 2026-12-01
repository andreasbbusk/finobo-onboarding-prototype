using FinoboPlatform.Infrastructure.Persistence;
using FinoboPlatform.Infrastructure.Persistence.Connection;

namespace FinoboPlatform.Api.Database;

/// <summary>
/// Asserts during host start that the application is not connected as the owner of
/// <c>platform.person</c>. See <c>docs/api/reference/data-layer.md</c>.
/// </summary>
internal sealed class ConnectedRoleStartupCheck(IServiceScopeFactory scopes) : IHostedService
{
    /// <summary>Runs the connected-role assertion before the host serves a request.</summary>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();

        await PlatformStartupChecks.VerifyConnectedRoleAsync(
            scope.ServiceProvider.GetRequiredService<PlatformDbContext>(),
            cancellationToken);
    }

    /// <summary>Nothing to stop — the check runs once, at start.</summary>
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
