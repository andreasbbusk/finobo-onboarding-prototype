using System.Text.Json.Serialization;

namespace FinoboPlatform.Api.Modules.Auth.Responses;

/// <summary>The registration that was opened, and nothing else — no account exists yet.</summary>
/// <param name="FlowId">The opaque handle <c>POST /auth/signup/confirm</c> presents with the mailed code.</param>
public sealed record SignUpResponse([property: JsonPropertyName("flowId")] Guid FlowId);
