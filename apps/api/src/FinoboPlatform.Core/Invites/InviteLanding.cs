namespace FinoboPlatform.Core.Invites;

/// <summary>
/// What the landing page needs from a live invite: whether the invitee already has a
/// login. No email — a public lookup must not become an address oracle.
/// </summary>
/// <param name="HasLogin">True when the invited person has an <c>auth_user_id</c>.</param>
public sealed record InviteLanding(bool HasLogin);
