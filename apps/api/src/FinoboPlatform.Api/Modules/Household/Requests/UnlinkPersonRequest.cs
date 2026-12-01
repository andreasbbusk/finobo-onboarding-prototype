using System.Text.Json.Serialization;

// Public because the source generator behind AddValidation resolves only public types
// and skips an internal one with no diagnostic, which would leave the document
// publishing constraints nothing enforces. RequestDtoContractTests is the guard.
namespace FinoboPlatform.Api.Modules.Household.Requests;

/// <summary>Which person to remove from the caller's household.</summary>
public sealed class UnlinkPersonRequest
{
    /// <summary>The person row's id.</summary>
    [JsonPropertyName("person_id")]
    public required Guid PersonId { get; set; }
}
