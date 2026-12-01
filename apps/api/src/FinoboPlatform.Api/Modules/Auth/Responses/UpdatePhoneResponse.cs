namespace FinoboPlatform.Api.Modules.Auth.Responses;

/// <summary>The handle for a texted phone change; the account keeps the old number until the code comes back.</summary>
/// <param name="FlowId">What the confirm step presents alongside the code.</param>
public sealed record UpdatePhoneResponse(Guid FlowId);
