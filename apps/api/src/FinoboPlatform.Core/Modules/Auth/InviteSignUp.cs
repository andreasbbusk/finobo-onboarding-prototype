namespace FinoboPlatform.Core.Modules.Auth;

/// <summary>A registration opened from an invite link.</summary>
/// <param name="FlowId">The opaque handle <c>POST /auth/signup/confirm</c> presents with the mailed code.</param>
/// <param name="MaskedEmail">The invited address, masked by <see cref="Auth.MaskedEmail"/>.</param>
public sealed record InviteSignUp(Guid FlowId, string MaskedEmail);
