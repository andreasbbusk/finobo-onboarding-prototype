using System.Text.Encodings.Web;
using System.Text.Json;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Core.Contracts;
using FinoboPlatform.Core.Modules.Loans;

namespace FinoboPlatform.Core.Modules.Address.Enrichment;

/// <summary>
/// The bounds a stored or incoming property has to satisfy before it is handed on. A blob
/// that fails them is treated as a cache miss rather than as an error.
/// </summary>
public static class EnrichedPropertyRules
{
    /// <summary>Longest street line the contract accepts.</summary>
    public const int AddressMaxLength = 255;

    /// <summary>Longest town name the contract accepts.</summary>
    public const int CityMaxLength = 120;

    /// <summary>Lowest Danish postcode, the one the calculator takes.</summary>
    public const int ZipCodeMinimum = PropertyInput.LowestPostcode;

    /// <summary>Highest Danish postcode, the one the calculator takes.</summary>
    public const int ZipCodeMaximum = PropertyInput.HighestPostcode;

    /// <summary>Smallest weighted floor area, in whole square metres, the contract accepts.</summary>
    public const int SquareMetersMinimum = 0;

    /// <summary>Largest weighted floor area, in whole square metres, the contract accepts.</summary>
    public const int SquareMetersMaximum = 9999;

    /// <summary>
    /// Serialized-size cap on the provenance blob. Bounded because the blob crosses a public
    /// endpoint in both directions: this API produces it, and registration takes it back.
    /// </summary>
    public const int EnrichmentDataMaxJsonLength = 32_768;

    /// <summary>Shortest remaining term a registered loan publishes, in years.</summary>
    public const int RegisteredLoanTermYearsMinimum = 0;

    /// <summary>Longest remaining term a registered loan publishes, the one the calculator takes.</summary>
    public const int RegisteredLoanTermYearsMaximum = ExistingLoan.LongestTermYears;

    // Relaxed escaping so both sides count alike: the Zod refine measures JSON.stringify length, and
    // the default encoder would count a Danish rune as six characters.
    private static readonly JsonSerializerOptions Compact = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Whether <paramref name="property"/> satisfies the contract's bounds.</summary>
    public static bool Satisfied(EnrichedProperty property)
    {
        ArgumentNullException.ThrowIfNull(property);

        return Bounded(property.Address, AddressMaxLength)
            && Bounded(property.City, CityMaxLength)
            && property.ZipCode is >= ZipCodeMinimum and <= ZipCodeMaximum
            && property.SquareMeters is null or (>= SquareMetersMinimum and <= SquareMetersMaximum)
            && SignalledWhenValued(property)
            && KnownSource(property.EstimatedValueSource)
            && WithinEnrichmentDataCap(property.EnrichmentData)
            && property.RegisteredLoans is not null
            && property.RegisteredLoans.All(OnContract);
    }

    /// <summary>Its serialized length, as <c>JSON.stringify(value).length</c> counts it.</summary>
    public static int SerializedLengthOf(IReadOnlyDictionary<string, JsonElement> enrichmentData) =>
        JsonSerializer.Serialize(enrichmentData, Compact).Length;

    // Null fails: the contract field is non-nullable and the read-back options ignore nullable
    // annotations, so a stored null would reach a client that cannot parse it.
    private static bool Bounded(string? value, int maximum) =>
        value is not null && value.Length <= maximum;

    // A value without its rung leaves the client unable to say where the value came from, so the row
    // is refetched rather than served.
    private static bool SignalledWhenValued(EnrichedProperty property) =>
        property.EstimatedValueSignal is null
            ? property.EstimatedValue is null
            : property.EstimatedValue is not null && PropertyValueSignals.All.Contains(property.EstimatedValueSignal);

    private static bool KnownSource(string? source) =>
        source is null || PropertyValueSources.All.Contains(source);

    // Null fails for the reason the strings above do: a stored null list or a null loan in it would fail the response.
    // So do more decimals than the contract takes, which a row cached before the mapper rounded can hold.
    private static bool OnContract(RegisteredLoan? loan) =>
        loan is
        {
            Category: LoanCategories.Mortgage or LoanCategories.BankLoan,
            RemainingTermYears: null or (>= RegisteredLoanTermYearsMinimum and <= RegisteredLoanTermYearsMaximum),
            RateType: null or LoanRateTypes.Fixed or LoanRateTypes.Variable,
            VariableSubtype: null or LoanVariableSubtypes.FKort,
        }
        && DecimalPlaces.AtMost(loan.RemainingDebt, DanishKroner.Decimals)
        && (loan.InterestRate is null || DecimalPlaces.AtMost(loan.InterestRate.Value, InterestRates.Decimals));

    private static bool WithinEnrichmentDataCap(IReadOnlyDictionary<string, JsonElement>? enrichmentData) =>
        enrichmentData is null || SerializedLengthOf(enrichmentData) <= EnrichmentDataMaxJsonLength;
}
