using FinoboPlatform.Core.Modules.Meetings.Interfaces;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>The closed-day table in memory, starting with <paramref name="closedDays"/>, which a test can add to between reads.</summary>
internal sealed class ScriptedMeetingClosedDayRepository(params DateOnly[] closedDays) : IMeetingClosedDayRepository
{
    /// <summary>The closed days.</summary>
    internal HashSet<DateOnly> ClosedDays { get; } = [.. closedDays];

    /// <summary>Set to make every read fail with this instead of answering.</summary>
    internal Exception? Failure { get; init; }

    /// <summary>The closed days from <paramref name="first"/> through <paramref name="last"/>, or <see cref="Failure"/> where one is set.</summary>
    public Task<IReadOnlySet<DateOnly>> ListClosedDaysAsync(DateOnly first, DateOnly last, CancellationToken cancellationToken) =>
        Failure is null
            ? Task.FromResult<IReadOnlySet<DateOnly>>(ClosedDays.Where(day => day >= first && day <= last).ToHashSet())
            : Task.FromException<IReadOnlySet<DateOnly>>(Failure);
}
