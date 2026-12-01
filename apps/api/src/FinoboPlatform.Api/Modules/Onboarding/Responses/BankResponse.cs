using System.Text.Json.Serialization;

namespace FinoboPlatform.Api.Modules.Onboarding.Responses;

/// <summary>One bank.</summary>
/// <param name="Name">The bank's display name.</param>
public sealed record BankResponse(
    [property: JsonPropertyName("name")] string Name);
