namespace FinoboPlatform.Core.HubSpotUpload;

/// <summary>The initial lead: who the contact is, where they came from, and the visit they sent it from.</summary>
public sealed record LeadSubmission
{
    /// <summary>Who the lead is.</summary>
    public required LeadContact Contact { get; init; }

    /// <summary>Where they came from, where the browser sent any.</summary>
    public LeadAttribution? Attribution { get; init; }

    /// <summary>The visit the lead was sent from, where the browser sent one.</summary>
    public LeadVisit? Visit { get; init; }
}
