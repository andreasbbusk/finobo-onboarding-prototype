using FinoboPlatform.Core.ServiceTokens;
using FinoboPlatform.Core.ServiceTokens.Interfaces;
using FinoboPlatform.Core.ServiceTokens.Verification;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>
/// Stands in for <c>platform.service_token</c> behind the real guard, verifier and hashing, keyed by
/// hash, because a fake keyed on the plaintext would pass whether or not anything hashed it.
/// </summary>
internal sealed class ScriptedServiceTokenRepository : IServiceTokenVerificationStore
{
    private readonly Dictionary<(ServiceTokenPurpose Purpose, string Hash), ActiveServiceToken> _active = [];

    private readonly List<(ServiceTokenPurpose Purpose, string Hash)> _lookups = [];

    private readonly List<Guid> _stamps = [];

    /// <summary>The id the scripted row carries, and therefore the id stamped.</summary>
    internal static Guid TokenId { get; } = Guid.Parse("6c1d5a2e-3f47-4a1b-9c8d-0e5f7a2b3c4d");

    /// <summary>Set to make the lookup fail the way an unreachable database does.</summary>
    internal Exception? LookupFailure { get; set; }

    /// <summary>Every lookup, by purpose and hash, in order.</summary>
    internal IReadOnlyList<(ServiceTokenPurpose Purpose, string Hash)> Lookups => _lookups;

    /// <summary>Every <c>last_used_at</c> stamp, in order.</summary>
    internal IReadOnlyList<Guid> Stamps => _stamps;

    /// <summary>Scripts an active row for a purpose and a plaintext secret.</summary>
    internal ScriptedServiceTokenRepository Holding(
        ServiceTokenPurpose purpose,
        string rawToken,
        DateTimeOffset? expiresAt = null)
    {
        _active[(purpose, ServiceTokenSecret.Hash(rawToken))] = new ActiveServiceToken(TokenId, expiresAt);

        return this;
    }

    public Task<ActiveServiceToken?> FindActiveByHashAsync(
        ServiceTokenPurpose purpose,
        string tokenHash,
        CancellationToken cancellationToken)
    {
        _lookups.Add((purpose, tokenHash));

        return LookupFailure is { } failure
            ? Task.FromException<ActiveServiceToken?>(failure)
            : Task.FromResult(_active.GetValueOrDefault((purpose, tokenHash)));
    }

    public Task TouchLastUsedAsync(Guid tokenId, CancellationToken cancellationToken)
    {
        _stamps.Add(tokenId);

        return Task.CompletedTask;
    }
}
