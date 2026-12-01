namespace FinoboPlatform.Core.Auth.Callers;

/// <summary>
/// The account behind a request. Its own type rather than the provider's, so replacing
/// the provider does not reach a module.
/// </summary>
/// <param name="Id">The account id every <c>platform.person</c> hangs off.</param>
/// <param name="Email">The account's email, absent for a phone-only account.</param>
public sealed record AuthenticatedUser(Guid Id, string? Email);
