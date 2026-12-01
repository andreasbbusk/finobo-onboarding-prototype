namespace FinoboPlatform.Core.Auth;

/// <summary>The contact details <c>platform.person</c> holds for an account.</summary>
/// <param name="PhoneConfirmed">Whether a code has proved <paramref name="Phone"/>.</param>
public sealed record PersonContact(string? Email, string? Phone, bool PhoneConfirmed = false);
