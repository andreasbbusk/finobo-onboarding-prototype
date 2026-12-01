using System.Text.Json.Serialization;

namespace FinoboPlatform.Api.Modules.Onboarding.Responses;

/// <summary>The registration that was opened over the persisted case. No account exists yet.</summary>
/// <param name="FlowId">The opaque handle <c>POST /onboarding/confirm-account</c> presents with the mailed code.</param>
public sealed record CreateAccountResponse([property: JsonPropertyName("flowId")] Guid FlowId);
