namespace FinoboPlatform.Core.Modules.Meetings.Interfaces;

/// <summary><c>platform.finobo_consultant</c>: the consultant group's members, filled daily from Graph and HubSpot. See <c>docs/api/modules/meetings.md</c>.</summary>
public interface IFinoboConsultantRepository
{
    /// <summary>The consultant's HubSpot owner id; null where they have no row or no owner id yet.</summary>
    Task<string?> FindOwnerIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The consultant's first name and photo; null where they have no row or no first name.</summary>
    Task<MeetingConsultant?> FindConsultantAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Stores <paramref name="member"/>'s mail and names, inserting their row where there is none, and returns its owner id.</summary>
    /// <param name="activeFrom">Fills an empty <c>active_from</c>; null leaves it as it is.</param>
    /// <returns>The row's owner id, null where it has none, as after a changed mail, which clears it.</returns>
    Task<string?> SaveMemberAsync(MeetingConsultant member, DateOnly? activeFrom, CancellationToken cancellationToken);

    /// <summary>Stores <paramref name="ownerId"/> on the consultant's row.</summary>
    Task SaveOwnerIdAsync(Guid id, string ownerId, CancellationToken cancellationToken);

    /// <summary>Stores <paramref name="photo"/> on the consultant's row, writing nothing where it holds that photo already.</summary>
    /// <param name="photo">A data URI; null where the consultant has none.</param>
    Task SavePhotoAsync(Guid id, string? photo, CancellationToken cancellationToken);

    /// <summary>The dates of each of <paramref name="consultantIds"/> whose row is complete: both names, an owner id and a start.</summary>
    Task<IReadOnlyList<MeetingConsultantDates>> ListBookableDatesAsync(IReadOnlyCollection<Guid> consultantIds, CancellationToken cancellationToken);
}
