namespace FinoboPlatform.Core.Modules.Household;

/// <summary>
/// The issue payload for <c>IInvite&lt;HouseholdInvite&gt;</c>: who to invite.
/// Send looks the email up and reuses that person when they already exist.
/// </summary>
/// <param name="Email">The address to invite.</param>
/// <param name="FirstName">Given name. Written on the person only when send creates a placeholder.</param>
public sealed record HouseholdInvite(string Email, string FirstName);
