using System.Text.Json.Serialization;

// Public: AddValidation's source generator silently skips internal types (RequestDtoContractTests).
namespace FinoboPlatform.Api.Modules.Person.Requests;

/// <summary>The consent decision being recorded. Source and policy version are stamped server-side.</summary>
public sealed class UpdateConsentRequest
{
    /// <summary>Whether the caller grants this consent. Required — an empty body is a 400.</summary>
    [JsonPropertyName("granted")]
    // The `required` modifier and not [Required]: [Required] fails only on null, so on
    // a bool it enforces nothing and `{}` would bind as granted: false and answer 200.
    public required bool Granted { get; init; }
}
