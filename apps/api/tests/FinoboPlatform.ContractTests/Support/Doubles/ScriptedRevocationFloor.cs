using FinoboPlatform.Core.Auth.Interfaces;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>Stands in for <c>platform.person.sessions_valid_from</c>; a write moves what the read answers.</summary>
/// <param name="floor">The initial floor; <see langword="null"/> is an unrevoked account.</param>
internal sealed class ScriptedRevocationFloor(DateTimeOffset? floor = null)
    : IRevocationFloorReader, IRevocationFloorWriter
{
    private readonly List<Guid> _asked = [];

    private readonly List<(Guid AccountId, DateTimeOffset Floor)> _raised = [];

    /// <summary>Every account the requirement asked about, in order.</summary>
    internal IReadOnlyList<Guid> Asked => _asked;

    /// <summary>Every floor written, in order.</summary>
    internal IReadOnlyList<(Guid AccountId, DateTimeOffset Floor)> Raised => _raised;

    /// <summary>What the next read answers with.</summary>
    internal DateTimeOffset? Floor { get; set; } = floor;

    /// <inheritdoc/>
    public Task<DateTimeOffset?> FindFloorAsync(Guid authUserId, CancellationToken cancellationToken)
    {
        _asked.Add(authUserId);

        return Task.FromResult(Floor);
    }

    /// <inheritdoc/>
    public Task RaiseFloorAsync(Guid authUserId, DateTimeOffset floor, CancellationToken cancellationToken)
    {
        _raised.Add((authUserId, floor));
        Floor = floor;

        return Task.CompletedTask;
    }
}
