using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Api.OpenApi.Document;
using FinoboPlatform.Core.Contracts;
using FinoboPlatform.Core.Modules.Person;
using FinoboPlatform.Core.Primitives;

// Public because the source generator behind AddValidation resolves only public types
// and skips an internal one with no diagnostic, which would leave the document
// publishing constraints nothing enforces. RequestDtoContractTests is the guard.
namespace FinoboPlatform.Api.Modules.Person.Requests;

/// <summary>
/// Current income for a household-member write. History is GET-only. Omit a key to skip;
/// send <c>0</c> to set zero. Do not send null.
/// </summary>
public sealed class EconomyWrite : IValidatableObject
{
    /// <summary>What a net income above the gross figure is rejected with.</summary>
    internal const string NetExceedsGrossMessage = "net_income_monthly must not exceed gross_income_monthly";

    /// <summary>What an <c>economy</c> object that names neither figure is rejected with.</summary>
    internal const string EmptyMessage = "economy must name gross_income_monthly or net_income_monthly";

    /// <summary>
    /// Gross monthly income in kroner, adult only. Omit to skip; send <c>0</c> to set
    /// zero. Do not send null.
    /// </summary>
    [JsonPropertyName("gross_income_monthly")]
    [Range(0d, PersonFieldRules.MaxIncomeMonthlyDkk)]
    [MaxDecimals(DanishKroner.Decimals)]
    public decimal GrossIncomeMonthly
    {
        get => GrossIncomeMonthlyPatch.Value;
        set => GrossIncomeMonthlyPatch = Present(value);
    }

    /// <summary>
    /// Net monthly income in kroner, adult only. Must not exceed <c>gross_income_monthly</c>.
    /// Omit to skip; send <c>0</c> to set zero. Do not send null.
    /// </summary>
    [JsonPropertyName("net_income_monthly")]
    [Range(0d, PersonFieldRules.MaxIncomeMonthlyDkk)]
    [MaxDecimals(DanishKroner.Decimals)]
    public decimal NetIncomeMonthly
    {
        get => NetIncomeMonthlyPatch.Value;
        set => NetIncomeMonthlyPatch = Present(value);
    }

    /// <summary>The <c>gross_income_monthly</c> the payload carried, absent when the key was omitted.</summary>
    [JsonIgnore]
    internal PatchValue<decimal> GrossIncomeMonthlyPatch { get; private set; }

    /// <summary>The <c>net_income_monthly</c> the payload carried, absent when the key was omitted.</summary>
    [JsonIgnore]
    internal PatchValue<decimal> NetIncomeMonthlyPatch { get; private set; }

    /// <summary>Whether the payload named any figure.</summary>
    internal bool AnyFieldProvided() => GrossIncomeMonthlyPatch.Provided || NetIncomeMonthlyPatch.Provided;

    /// <summary>The income-order rule OpenAPI cannot express: net cannot exceed gross.</summary>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!AnyFieldProvided())
        {
            yield return new ValidationResult(EmptyMessage);
        }

        if (GrossIncomeMonthlyPatch.Provided
            && NetIncomeMonthlyPatch.Provided
            && NetIncomeMonthly > GrossIncomeMonthly)
        {
            yield return new ValidationResult(
                NetExceedsGrossMessage,
                [nameof(GrossIncomeMonthly), nameof(NetIncomeMonthly)]);
        }
    }

    // The serializer calls a setter only for a key the payload names. Zero is a value;
    // an omitted key stays the default PatchValue, whose Provided is false.
    private static PatchValue<T> Present<T>(T value) => new(true, value);
}
