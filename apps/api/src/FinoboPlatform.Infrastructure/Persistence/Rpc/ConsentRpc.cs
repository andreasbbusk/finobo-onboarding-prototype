using FinoboPlatform.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace FinoboPlatform.Infrastructure.Persistence.Rpc;

/// <summary>
/// The preference centre's consent function — the only reachable RPC that runs as
/// <c>authenticated</c>. See <c>docs/api/reference/postgres-functions.md</c>.
/// </summary>
public sealed class ConsentRpc(PlatformDbContext context)
{
    /// <summary>
    /// <c>platform.append_consent_event</c>: one consent event for the caller, whose person comes from
    /// <c>auth.uid()</c>. Raises <c>28000</c> with no claims and <c>P0002</c> with no person row.
    /// </summary>
    /// <returns>The stored row.</returns>
    public Task<ConsentEvent> AppendConsentEvent(
        string consentType,
        bool granted,
        string source,
        CancellationToken cancellationToken) =>
        context.ConsentEvents
            .FromSqlRaw(
                """
                select * from platform.append_consent_event(
                  p_consent_type => @consent_type,
                  p_granted      => @granted,
                  p_source       => @source
                )
                """,
                RpcParameter.Text("consent_type", consentType),
                RpcParameter.Boolean("granted", granted),
                RpcParameter.Text("source", source))
            // Untracked because the function has already performed the INSERT: a tracked
            // entity would make the next SaveChanges write the same row a second time.
            .AsNoTracking()
            .SingleAsync(cancellationToken);
}
