using System.ComponentModel.DataAnnotations;
using FinoboPlatform.Api.OpenApi.Document;

namespace FinoboPlatform.ContractTests.Support.Probes;

/// <summary>
/// One property per emitter behaviour these tests pin. Public, because <c>AddValidation</c>'s source
/// generator skips an internal type with no diagnostic.
/// </summary>
/// <param name="Source">The one multi-valued literal, so a transformer that maps only one value fails.</param>
public sealed record AnnotationProbe(
    [property: EmailAddress] string Email,
    [property: AllowedValues(true)] bool Accepted,
    [property: AllowedValues(false)] bool Persisted,
    [property: AllowedValues("fast", "raadtilbolig")] string Source,
    [property: MaxDecimals(2)] decimal Amount,
    int Term);
