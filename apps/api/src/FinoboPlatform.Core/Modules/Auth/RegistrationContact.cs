namespace FinoboPlatform.Core.Modules.Auth;

/// <summary>Who is registering: the address the code goes to, and the names the person row carries.</summary>
public sealed record RegistrationContact(string Email, string FirstName, string LastName);
