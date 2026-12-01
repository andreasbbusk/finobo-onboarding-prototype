namespace FinoboPlatform.Core.Auth;

/// <summary>The person row an address is registered on, and the account that owns it.</summary>
public sealed record RegisteredPerson(Guid PersonId, Guid AccountId);
