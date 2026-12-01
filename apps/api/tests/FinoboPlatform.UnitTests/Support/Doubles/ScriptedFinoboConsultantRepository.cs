using FinoboPlatform.Core.Modules.Meetings;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>The consultant table in memory, which a test seeds, reads back or makes fail.</summary>
internal sealed class ScriptedFinoboConsultantRepository : IFinoboConsultantRepository
{
    /// <summary>Each row's owner id by consultant id; null is a row without one.</summary>
    internal Dictionary<Guid, string?> OwnerIds { get; } = [];

    /// <summary>The dates of each complete row.</summary>
    internal List<MeetingConsultantDates> BookableDates { get; } = [];

    /// <summary>Every member saved, with the start it was saved with, in order.</summary>
    internal List<(MeetingConsultant Member, DateOnly? ActiveFrom)> SavedMembers { get; } = [];

    /// <summary>Each row's first name and photo by consultant id, as a booking's answer reads them.</summary>
    internal Dictionary<Guid, MeetingConsultant> Consultants { get; } = [];

    /// <summary>Each row's photo by consultant id, as the sync stores them; null is a row without one.</summary>
    internal Dictionary<Guid, string?> Photos { get; } = [];

    /// <summary>Where set, every read and every member save fails with this.</summary>
    internal Exception? Failure { get; set; }

    /// <summary>Where set, every read of a consultant's first name and photo fails with this.</summary>
    internal Exception? ConsultantFailure { get; set; }

    /// <summary>The failure each consultant's photo save fails with, by consultant id.</summary>
    internal Dictionary<Guid, Exception> PhotoSaveFailures { get; } = [];

    /// <summary>A table where each of <paramref name="consultantIds"/> has a complete row, started long ago and with no end.</summary>
    internal static ScriptedFinoboConsultantRepository Bookable(params Guid[] consultantIds)
    {
        var repository = new ScriptedFinoboConsultantRepository();
        repository.BookableDates.AddRange(consultantIds.Select(id => new MeetingConsultantDates(id, DateOnly.MinValue, InactiveFrom: null)));

        return repository;
    }

    /// <summary>The row's owner id, or <see cref="Failure"/>.</summary>
    public Task<string?> FindOwnerIdAsync(Guid id, CancellationToken cancellationToken) =>
        Failure is { } failure ? Task.FromException<string?>(failure) : Task.FromResult(OwnerIds.GetValueOrDefault(id));

    /// <summary>The row in <see cref="Consultants"/>, or <see cref="ConsultantFailure"/>.</summary>
    public Task<MeetingConsultant?> FindConsultantAsync(Guid id, CancellationToken cancellationToken) =>
        ConsultantFailure is { } failure ? Task.FromException<MeetingConsultant?>(failure) : Task.FromResult(Consultants.GetValueOrDefault(id));

    /// <summary>Records the member, adds a row without an owner id where there is none, and answers the row's owner id.</summary>
    public Task<string?> SaveMemberAsync(MeetingConsultant member, DateOnly? activeFrom, CancellationToken cancellationToken)
    {
        if (Failure is { } failure)
        {
            return Task.FromException<string?>(failure);
        }

        SavedMembers.Add((member, activeFrom));
        OwnerIds.TryAdd(member.Id, null);

        return Task.FromResult(OwnerIds[member.Id]);
    }

    /// <summary>Stores the owner id on the row.</summary>
    public Task SaveOwnerIdAsync(Guid id, string ownerId, CancellationToken cancellationToken)
    {
        OwnerIds[id] = ownerId;

        return Task.CompletedTask;
    }

    /// <summary>Stores the photo on the row, or fails with the consultant's failure in <see cref="PhotoSaveFailures"/>.</summary>
    public Task SavePhotoAsync(Guid id, string? photo, CancellationToken cancellationToken)
    {
        if (PhotoSaveFailures.TryGetValue(id, out var failure))
        {
            return Task.FromException(failure);
        }

        Photos[id] = photo;

        return Task.CompletedTask;
    }

    /// <summary>The dates in <see cref="BookableDates"/> of the consultants asked about, or <see cref="Failure"/>.</summary>
    public Task<IReadOnlyList<MeetingConsultantDates>> ListBookableDatesAsync(IReadOnlyCollection<Guid> consultantIds, CancellationToken cancellationToken) =>
        Failure is { } failure
            ? Task.FromException<IReadOnlyList<MeetingConsultantDates>>(failure)
            : Task.FromResult<IReadOnlyList<MeetingConsultantDates>>([.. BookableDates.Where(dates => consultantIds.Contains(dates.ConsultantId))]);
}
