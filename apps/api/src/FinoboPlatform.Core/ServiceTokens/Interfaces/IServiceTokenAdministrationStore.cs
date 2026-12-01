using FinoboPlatform.Core.ServiceTokens.Administration;

namespace FinoboPlatform.Core.ServiceTokens.Interfaces;

/// <summary>
/// Mint, revoke and list against <c>platform.service_token</c>. Registered by the CLI's
/// host alone, the security boundary in <c>docs/api/shared/service-tokens.md</c>.
/// </summary>
public interface IServiceTokenAdministrationStore
{
    /// <summary>Writes a newly minted token and returns its id.</summary>
    Task<Guid> InsertAsync(ServiceTokenRegistration registration, CancellationToken cancellationToken);

    /// <summary>Flips an active token to revoked.</summary>
    /// <returns><see langword="false"/> when no active row carried that id — unknown, or already revoked.</returns>
    Task<bool> RevokeAsync(Guid tokenId, CancellationToken cancellationToken);

    /// <summary>Every active token for a purpose, newest first.</summary>
    Task<IReadOnlyList<ServiceTokenSummary>> ListActiveAsync(
        ServiceTokenPurpose purpose,
        CancellationToken cancellationToken);
}
