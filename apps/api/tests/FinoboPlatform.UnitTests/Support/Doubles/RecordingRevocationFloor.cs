using FinoboPlatform.Core.Auth.Interfaces;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>Records every floor a service raised, and can refuse the write.</summary>
internal sealed class RecordingRevocationFloor : IRevocationFloorWriter
{
    private readonly List<(Guid AccountId, DateTimeOffset Floor)> _raised = [];

    /// <summary>Every floor written, in order.</summary>
    internal IReadOnlyList<(Guid AccountId, DateTimeOffset Floor)> Raised => _raised;

    /// <summary>An order shared with another seam, so a sequence spanning both can be pinned.</summary>
    internal CallJournal? Journal { get; set; }

    /// <summary>Set to make the next write throw.</summary>
    internal Exception? Failure { get; set; }

    /// <inheritdoc/>
    public Task RaiseFloorAsync(Guid authUserId, DateTimeOffset floor, CancellationToken cancellationToken)
    {
        if (Failure is { } refused)
        {
            return Task.FromException(refused);
        }

        _raised.Add((authUserId, floor));
        Journal?.Record(nameof(RaiseFloorAsync));

        return Task.CompletedTask;
    }
}
