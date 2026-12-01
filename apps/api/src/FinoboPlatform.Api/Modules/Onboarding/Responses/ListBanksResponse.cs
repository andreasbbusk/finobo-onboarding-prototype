using System.Text.Json.Serialization;

namespace FinoboPlatform.Api.Modules.Onboarding.Responses;

/// <summary>The banks a customer can pick from, sorted by name.</summary>
/// <param name="Banks">One per bank, without the option for a bank not listed.</param>
/// <param name="Other">The option for a bank not listed, or null where there is none.</param>
public sealed record ListBanksResponse(
    [property: JsonPropertyName("banks")] IReadOnlyList<BankResponse> Banks,
    [property: JsonPropertyName("other")] BankResponse? Other);
