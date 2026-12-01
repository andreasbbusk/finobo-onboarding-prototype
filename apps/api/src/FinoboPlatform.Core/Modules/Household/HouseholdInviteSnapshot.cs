namespace FinoboPlatform.Core.Modules.Household;

/// <summary>The household's live invite, as <c>GET /household</c> publishes it. No token.</summary>
/// <param name="Email">The invited address, joined from the invited person.</param>
/// <param name="ExpiresAt">When the invite stops being acceptable.</param>
/// <param name="CreatedAt">When it was sent.</param>
public sealed record HouseholdInviteSnapshot(string Email, DateTimeOffset ExpiresAt, DateTimeOffset CreatedAt);
