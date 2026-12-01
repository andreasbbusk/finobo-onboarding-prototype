using FinoboPlatform.Core.Modules.Meetings.Interfaces;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>The closed-day table in memory, which a test can add to between reads.</summary>
internal sealed class ScriptedMeetingClosedDayRepository : IMeetingClosedDayRepository
{
    /// <summary>The closed days.</summary>
    internal HashSet<DateOnly> ClosedDays { get; } = [];

    /// <summary>The closed days from <paramref name="first"/> through <paramref name="last"/>.</summary>
    public Task<IReadOnlySet<DateOnly>> ListClosedDaysAsync(DateOnly first, DateOnly last, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlySet<DateOnly>>(ClosedDays.Where(day => day >= first && day <= last).ToHashSet());
}
