using FinoboPlatform.Core.ServiceTokens;
using FinoboPlatform.Core.ServiceTokens.Administration;
using FinoboPlatform.Core.ServiceTokens.Interfaces;
using FinoboPlatform.Core.ServiceTokens.Verification;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>
/// A scripted <c>platform.service_token</c> for both halves of the store, keyed by hash, because a
/// fake keyed on the plaintext would pass whether or not the service hashed anything.
/// </summary>
internal sealed class RecordingServiceTokenRepository
    : IServiceTokenVerificationStore, IServiceTokenAdministrationStore
{
    private readonly Dictionary<(ServiceTokenPurpose Purpose, string Hash), ActiveServiceToken> _active =
        new();

    private readonly List<(ServiceTokenPurpose Purpose, string Hash)> _lookups = [];

    private readonly List<Guid> _stamps = [];

    /// <summary>Set to make the lookup fail the way an unreachable database does.</summary>
    internal Exception? LookupFailure { get; set; }

    /// <summary>Set to make the <c>last_used_at</c> stamp fail.</summary>
    internal Exception? StampFailure { get; set; }

    /// <summary>Set to make mint, revoke and list fail the way an unreachable database does.</summary>
    internal Exception? AdministrationFailure { get; set; }

    private Task _stampGate = Task.CompletedTask;

    /// <summary>What <c>revoke</c> answers — <see langword="false"/> is a zero-row update.</summary>
    internal bool RevokeSucceeds { get; set; } = true;

    /// <summary>Every lookup, in order, with the value the service actually presented.</summary>
    internal IReadOnlyList<(ServiceTokenPurpose Purpose, string Hash)> Lookups => _lookups;

    /// <summary>Every <c>last_used_at</c> stamp, in order.</summary>
    internal IReadOnlyList<Guid> Stamps => _stamps;

    /// <summary>What <c>create</c> wrote, so a test can prove the plaintext stayed out of it.</summary>
    internal ServiceTokenRegistration? Inserted { get; private set; }

    /// <summary>Ids passed to <c>revoke</c>.</summary>
    internal List<Guid> Revoked { get; } = [];

    /// <summary>What <c>list</c> answers.</summary>
    internal List<ServiceTokenSummary> Active { get; } = [];

    /// <summary>Scripts an active row for a purpose and a plaintext secret.</summary>
    internal RecordingServiceTokenRepository Holding(
        ServiceTokenPurpose purpose,
        string rawToken,
        Guid tokenId,
        DateTimeOffset? expiresAt = null)
    {
        _active[(purpose, ServiceTokenSecret.Hash(rawToken))] = new ActiveServiceToken(tokenId, expiresAt);

        return this;
    }

    /// <summary>Records the lookup, then answers from the scripted rows.</summary>
    /// <returns>The row, or <see langword="null"/> where no hash matched.</returns>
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

    /// <summary>
    /// Holds the stamp open until <paramref name="gate"/> completes, so "the verifier waited" is a
    /// fact about its task rather than a race with the thread pool.
    /// </summary>
    internal void HoldStampUntil(Task gate) => _stampGate = gate;

    /// <summary>Waits on the gate, records the stamp, then fails if <see cref="StampFailure"/> is set.</summary>
    public async Task TouchLastUsedAsync(Guid tokenId, CancellationToken cancellationToken)
    {
        await _stampGate;

        _stamps.Add(tokenId);

        if (StampFailure is { } failure)
        {
            throw failure;
        }
    }

    /// <summary>Keeps the registration in <see cref="Inserted"/> and answers <see cref="InsertedId"/>.</summary>
    public Task<Guid> InsertAsync(ServiceTokenRegistration registration, CancellationToken cancellationToken)
    {
        if (AdministrationFailure is { } failure)
        {
            return Task.FromException<Guid>(failure);
        }

        Inserted = registration;

        return Task.FromResult(InsertedId);
    }

    /// <summary>The id <see cref="InsertAsync"/> answers with.</summary>
    internal Guid InsertedId { get; init; } = Guid.Parse("00000000-0000-4000-8000-000000000001");

    /// <summary>Records the id and answers <see cref="RevokeSucceeds"/>.</summary>
    public Task<bool> RevokeAsync(Guid tokenId, CancellationToken cancellationToken)
    {
        if (AdministrationFailure is { } failure)
        {
            return Task.FromException<bool>(failure);
        }

        Revoked.Add(tokenId);

        return Task.FromResult(RevokeSucceeds);
    }

    /// <summary>Answers with <see cref="Active"/>, whatever purpose is asked for.</summary>
    public Task<IReadOnlyList<ServiceTokenSummary>> ListActiveAsync(
        ServiceTokenPurpose purpose,
        CancellationToken cancellationToken) =>
        AdministrationFailure is { } failure
            ? Task.FromException<IReadOnlyList<ServiceTokenSummary>>(failure)
            : Task.FromResult<IReadOnlyList<ServiceTokenSummary>>([.. Active]);
}
