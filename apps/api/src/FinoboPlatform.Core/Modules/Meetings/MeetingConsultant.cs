namespace FinoboPlatform.Core.Modules.Meetings;

/// <summary>A customer consultant a meeting can be booked with.</summary>
/// <param name="Id">Their Entra object id.</param>
/// <param name="Email">Their mail; null where the scheduler has none, as the stub.</param>
/// <param name="Photo">A data URI of their photo; null where none was read.</param>
/// <param name="LastName">Their surname; null where the scheduler has none.</param>
public sealed record MeetingConsultant(Guid Id, string FirstName, string? Email = null, string? Photo = null, string? LastName = null);
