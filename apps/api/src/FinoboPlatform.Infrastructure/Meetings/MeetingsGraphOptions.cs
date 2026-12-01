using System.Diagnostics.CodeAnalysis;

namespace FinoboPlatform.Infrastructure.Meetings;

/// <summary>The identity the meeting link reads Graph with, and the group whose members are its consultants.</summary>
public sealed class MeetingsGraphOptions
{
    /// <summary>Configuration section this binds from.</summary>
    public const string SectionName = "Meetings:Graph";

    /// <summary>The client id of the API's own Graph identity.</summary>
    public string? ManagedIdentityClientId { get; set; }

    /// <summary>The Object ID of the environment's consultant group.</summary>
    public string? ConsultantGroupId { get; set; }

    /// <summary>Whether the consultant sync fills an empty <c>active_from</c> with today's Copenhagen date; never set in prod.</summary>
    public bool ActivateConsultants { get; set; }

    /// <summary>Whether both keys are set, without which the meeting link answers from its stub.</summary>
    [MemberNotNullWhen(true, nameof(ManagedIdentityClientId), nameof(ConsultantGroupId))]
    public bool HasKeys => !string.IsNullOrWhiteSpace(ManagedIdentityClientId) && !string.IsNullOrWhiteSpace(ConsultantGroupId);
}
