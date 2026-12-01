using Microsoft.EntityFrameworkCore;

namespace FinoboPlatform.Infrastructure.Persistence.Auth;

/// <summary>Removes <c>platform.auth_flow</c> rows no code can redeem any more.</summary>
internal static class AuthFlowRetention
{
    // Swept where a flow starts, as nothing else deletes an abandoned flow's address and handle.
    /// <summary>Deletes every expired flow, of every kind and every person.</summary>
    internal static Task<int> DeleteExpiredAsync(this PlatformDbContext database, CancellationToken cancellationToken) =>
        database.AuthFlows
            .Where(flow => flow.ExpiresAt <= DateTime.UtcNow)
            .ExecuteDeleteAsync(cancellationToken);
}
