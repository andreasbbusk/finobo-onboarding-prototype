namespace FinoboPlatform.Core.HubSpotUpload;

/// <summary>A lead's name and contact details.</summary>
public sealed record LeadContact
{
    /// <summary>Given name.</summary>
    public required string FirstName { get; init; }

    /// <summary>Family name.</summary>
    public required string LastName { get; init; }

    /// <summary>The address HubSpot identifies the contact by.</summary>
    public required string Email { get; init; }

    /// <summary>Canonical E.164, where the contact step already had one.</summary>
    public string? Phone { get; init; }
}
