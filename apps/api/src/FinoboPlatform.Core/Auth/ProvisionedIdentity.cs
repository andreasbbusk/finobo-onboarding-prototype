namespace FinoboPlatform.Core.Auth;

/// <summary>What a new person row starts with; the names come from the request, not the provider.</summary>
public sealed record ProvisionedIdentity(
    Guid AuthUserId,
    PersonContact Contact,
    string? FirstName = null,
    string? LastName = null);
