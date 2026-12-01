using System.Text.Json.Serialization;

namespace FinoboPlatform.Api.Errors;

/// <summary>The envelope body. Member order is the serialization order.</summary>
/// <param name="Code">The stable token clients branch on.</param>
/// <param name="Message">Human-readable text. Never the contract.</param>
/// <param name="Details">Absent from the response when null. See <c>docs/api/shared/errors.md</c>.</param>
internal sealed record ErrorBody(
    string Code,
    string Message,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    object? Details);
