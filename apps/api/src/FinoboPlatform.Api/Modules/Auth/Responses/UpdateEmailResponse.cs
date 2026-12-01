namespace FinoboPlatform.Api.Modules.Auth.Responses;

/// <summary>The handle for a mailed email change; the account keeps the old address until both codes come back.</summary>
/// <param name="FlowId">What both confirm steps present alongside their codes.</param>
public sealed record UpdateEmailResponse(Guid FlowId);
