using FinoboPlatform.Core.ServiceTokens.Interfaces;

namespace FinoboPlatform.Core.ServiceTokens.Administration;

/// <summary>
/// Mints, revokes and lists service tokens. Nothing registers it in the web host, which
/// is the security boundary in <c>docs/api/shared/service-tokens.md</c>.
/// </summary>
public sealed class ServiceTokenAdministration(IServiceTokenAdministrationStore store)
{
    /// <summary>Mints a token. The plaintext is returned once and never persisted.</summary>
    public async Task<MintedServiceToken> CreateAsync(
        ServiceTokenPurpose purpose,
        string name,
        DateTimeOffset? expiresAt,
        CancellationToken cancellationToken)
    {
        var token = ServiceTokenSecret.Generate();
        var registration = new ServiceTokenRegistration(
            purpose,
            name,
            ServiceTokenSecret.Hash(token),
            expiresAt);

        var id = await store.InsertAsync(registration, cancellationToken);

        return new MintedServiceToken(id, token);
    }

    /// <summary>Revokes a token, effective on the caller's next request.</summary>
    /// <exception cref="ServiceTokenNotFoundException">
    /// The id matched no active row, so a typo'd id never prints a "Revoked" confirmation.
    /// </exception>
    public async Task RevokeAsync(Guid tokenId, CancellationToken cancellationToken)
    {
        if (!await store.RevokeAsync(tokenId, cancellationToken))
        {
            throw new ServiceTokenNotFoundException(tokenId);
        }
    }

    /// <inheritdoc cref="IServiceTokenAdministrationStore.ListActiveAsync"/>
    public Task<IReadOnlyList<ServiceTokenSummary>> ListActiveAsync(
        ServiceTokenPurpose purpose,
        CancellationToken cancellationToken) =>
        store.ListActiveAsync(purpose, cancellationToken);
}
