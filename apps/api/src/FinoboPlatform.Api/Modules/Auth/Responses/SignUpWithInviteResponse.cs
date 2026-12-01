using System.Text.Json.Serialization;

namespace FinoboPlatform.Api.Modules.Auth.Responses;

/// <summary>The registration that was opened for the invited person — no account exists yet.</summary>
/// <param name="FlowId">The opaque handle <c>POST /auth/signup/confirm</c> presents with the mailed code.</param>
/// <param name="MaskedEmail">Where the code was mailed, masked: the first character, one • per remaining local-part character, then the domain. A one-character local part is masked entirely.</param>
public sealed record SignUpWithInviteResponse(
    [property: JsonPropertyName("flowId")] Guid FlowId,
    [property: JsonPropertyName("masked_email")] string MaskedEmail);
