using FinoboPlatform.Core.Modules.Meetings;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>A consultant table where every consultant asked about can be booked on any day, or every read of the dates fails.</summary>
internal sealed class ScriptedFinoboConsultantRepository : IFinoboConsultantRepository
{
    /// <summary>Set to make every read of the dates fail with this instead of answering.</summary>
    internal Exception? Failure { get; init; }

    /// <summary>The rows a booking's answer reads its consultant's first name and photo from; none by default.</summary>
    internal IReadOnlyList<MeetingConsultant> Consultants { get; init; } = [];

    /// <summary>Dates from the first day there is, with no end, for each consultant, or <see cref="Failure"/> where one is set.</summary>
    public Task<IReadOnlyList<MeetingConsultantDates>> ListBookableDatesAsync(IReadOnlyCollection<Guid> consultantIds, CancellationToken cancellationToken) =>
        Failure is null
            ? Task.FromResult<IReadOnlyList<MeetingConsultantDates>>([.. consultantIds.Select(id => new MeetingConsultantDates(id, DateOnly.MinValue, InactiveFrom: null))])
            : Task.FromException<IReadOnlyList<MeetingConsultantDates>>(Failure);

    /// <summary>The row in <see cref="Consultants"/>; null where there is none.</summary>
    public Task<MeetingConsultant?> FindConsultantAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Consultants.FirstOrDefault(consultant => consultant.Id == id));

    /// <summary>Not part of the meetings endpoints.</summary>
    public Task SavePhotoAsync(Guid id, string? photo, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <summary>Not part of the meetings endpoints.</summary>
    public Task<string?> FindOwnerIdAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <summary>Not part of the meetings endpoints.</summary>
    public Task<string?> SaveMemberAsync(MeetingConsultant member, DateOnly? activeFrom, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    /// <summary>Not part of the meetings endpoints.</summary>
    public Task SaveOwnerIdAsync(Guid id, string ownerId, CancellationToken cancellationToken) => throw new NotSupportedException();
}
