using System.Text.Json.Serialization;

namespace FinoboPlatform.Api.Modules.Auth.Responses;

/// <summary>The reset the confirm step presents its code against.</summary>
/// <param name="FlowId">The handle the confirmation carries; an unknown address gets one that opens nothing.</param>
public sealed record ForgotPasswordResponse([property: JsonPropertyName("flowId")] Guid FlowId);
