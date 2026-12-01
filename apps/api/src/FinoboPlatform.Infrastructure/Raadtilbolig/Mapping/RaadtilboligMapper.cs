using System.Globalization;
using System.Text.Json;
using FinoboPlatform.Calculator.Arithmetic;
using FinoboPlatform.Core.Contracts;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Address.Provider;
using FinoboPlatform.Core.Modules.Address.Search;
using FinoboPlatform.Infrastructure.Raadtilbolig.Payloads;

namespace FinoboPlatform.Infrastructure.Raadtilbolig.Mapping;

/// <summary>
/// Turns the provider's payloads into the shapes the contract publishes. It sits beside
/// the client rather than in <c>Core</c> because a second provider is a second mapper.
/// </summary>
internal static class RaadtilboligMapper
{
    /// <summary>The full term of a Danish mortgage, in years.</summary>
    private const int FullMortgageTermYears = 30;

    // How lenders quote a rate, and rounding to it drops the provider's floating-point noise. The response
    // contract takes at most InterestRates.Decimals.
    private const int QuotedRateDecimals = 2;

    // The longest street and city the contract takes, joined by the 7 characters of ", 1234 ".
    private const int LongestDisplayLine =
        EnrichedPropertyRules.AddressMaxLength + 7 + EnrichedPropertyRules.CityMaxLength;

    // Named constants rather than inline strings because registration reads this blob
    // back, so a typo would be a silent mismatch rather than a compile error.
    private static class Provenance
    {
        /// <summary>Which provider the value came from.</summary>
        internal const string Provider = "provider";

        /// <summary>Which version of the value ladder derived it.</summary>
        internal const string FormulaVersion = "formulaVersion";

        /// <summary>Which rung of the ladder the value came from.</summary>
        internal const string Signal = "signal";

        /// <summary>The provider's raw transfer type.</summary>
        internal const string TransferType = "transferType";
    }

    /// <summary>One autocomplete row as a suggestion.</summary>
    /// <param name="query">What the caller typed, read only by the last fallback.</param>
    /// <returns>The suggestion, or <c>null</c> where the provider matched no address or its slug is one enrich refuses.</returns>
    internal static AddressSuggestion? ToSuggestion(AutocompleteQueryV3 row, string query)
    {
        if (row.Address?.Slug is not { } slug || !RaadtilboligInput.AcceptsSlug(slug))
        {
            return null;
        }

        // The provider puts the display-quality address in `query`, Danish characters
        // and all, while the slug is ASCII-folded. Prefer the text.
        if (AddressText.ParseDisplayLine(row.Query) is { } fromText)
        {
            return Suggestion(slug, AddressText.Compose(fromText), fromText);
        }

        if (AddressText.ParseSlug(slug) is not { } fromSlug)
        {
            var typed = query.Trim();

            return new AddressSuggestion(slug, typed) { Address = typed, ZipCode = 0, City = string.Empty };
        }

        return Suggestion(
            slug,
            AddressText.ComposeCased(fromSlug),
            fromSlug with { Street = AddressText.TitleCase(fromSlug.Street) });
    }

    /// <summary>A property answer as the enriched property the contract publishes.</summary>
    /// <returns><see langword="null"/> where the answer carries no property.</returns>
    internal static EnrichedProperty? ToEnrichedProperty(HousingResponseV3 answer) =>
        answer.Property is { } property ? ToEnrichedProperty(property, PropertyLoansOf(answer)) : null;

    /// <summary>Why a property answer carries no property: its link status, and the known types of the properties it names.</summary>
    internal static AddressProviderMiss ToMiss(HousingResponseV3 answer) =>
        new(answer.AddressLinkStatus == HousingResponseV3.Unresolved)
        {
            CandidateTypes = [.. (answer.PropertyCandidates ?? [])
                .Select(candidate => PropertyTypes.Known(candidate?.PropertyType))
                .OfType<string>()],
        };

    /// <summary>One property's facts and its own loans as the enriched property the contract publishes.</summary>
    internal static EnrichedProperty ToEnrichedProperty(HousingPropertyV3 property, IReadOnlyList<HousingLoan> loans)
    {
        var parts = AddressPartsOf(property);
        var (value, signal) = EstimatedValue.Of(property);

        return new EnrichedProperty
        {
            Address = parts.Street,
            ZipCode = parts.ZipCode,
            City = parts.City,
            PropertyType = PropertyTypes.Label(property.PropertyType),
            SquareMeters = WholeSquareMetres(property.WeightedArea),
            EstimatedValue = value,
            EstimatedValueSignal = EstimatedValue.PublishedValue(signal),
            BbrNumber = property.PropertyId?.ToString(CultureInfo.InvariantCulture),
            EnrichmentData = ProvenanceOf(property, signal),
            Facts = FactsOf(property),
            RegisteredLoans = [.. loans.Select(RegisteredLoanOf).OfType<RegisteredLoan>()],
        };
    }

    /// <summary>The address the customer picked, as a property with nothing the provider would have added.</summary>
    /// <returns><see langword="null"/> where neither the label nor the slug reads as an address the contract takes.</returns>
    internal static EnrichedProperty? ToFallbackProperty(string slug, string? displayLabel)
    {
        var fromSlug = AddressText.ParseSlug(slug) is { } parsed
            ? parsed with { Street = AddressText.TitleCase(parsed.Street) }
            : (ParsedAddress?)null;

        return FallbackOf(slug, LabelAddressOf(displayLabel)) ?? FallbackOf(slug, fromSlug);
    }

    // The display-line regex is quadratic in its input, and the label is unauthenticated caller text.
    private static ParsedAddress? LabelAddressOf(string? displayLabel) =>
        displayLabel is { Length: <= LongestDisplayLine } ? AddressText.ParseDisplayLine(displayLabel) : null;

    // Bounds-checked because the label and slug are the caller's own text. The slug stays in enrichmentData,
    // where the calculation's facts lookup reads it back.
    private static EnrichedProperty? FallbackOf(string slug, ParsedAddress? address)
    {
        if (address is not { } parts)
        {
            return null;
        }

        var property = new EnrichedProperty
        {
            Address = parts.Street,
            ZipCode = parts.ZipCode,
            City = parts.City,
            PropertyType = null,
            SquareMeters = null,
            EstimatedValue = null,
            BbrNumber = null,
            EnrichmentData = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
            {
                [EnrichedProperty.EnrichmentDataSlugKey] = Text(slug),
            },
            RegisteredLoans = [],
        };

        return EnrichedPropertyRules.Satisfied(property) ? property : null;
    }

    // Only a matched link's own property records: an unresolved link may be another household's, and a
    // building's or a cooperative's debt is not the owner's. With an error set, the loans sent may be incomplete.
    private static IReadOnlyList<HousingLoan> PropertyLoansOf(HousingResponseV3 answer) =>
        answer is { Error: null, AddressLinkStatus: HousingResponseV3.Matched, RegistryObjects: { } registryObjects }
            ? [.. registryObjects
                .Where(registryObject => registryObject is { RegistryKind: RegistryObject.PropertyKind })
                .SelectMany(registryObject => registryObject.Loans ?? [])]
            : [];

    // To the øre, because the calculation request the client prefills takes two decimals. A lien whose
    // balance rounds to 0 is an old mortgage deed rather than debt.
    private static RegisteredLoan? RegisteredLoanOf(HousingLoan? loan) =>
        loan is { PrincipalBalance: { } raw }
        && Rounded(raw, DanishKroner.Decimals) is > 0m and var balance
        && LoanTypes.Category(loan.LoanType) is { } category
            ? new RegisteredLoan
            {
                Category = category,
                RemainingDebt = balance,
                InterestRate = AllInRate(loan),
                RemainingTermYears = WholeYears(loan.RemainingLoanTermYears),
                RateType = LoanVariants.RateType(loan.LoanVariant),
                VariableSubtype = LoanVariants.VariableSubtype(loan.LoanVariant),
                RefinancingDate = loan.RefinanceDate,
                Lender = loan.Lender,
                LenderCvr = CvrOf(loan.LenderVat),
                RegistrationSubmitterCvr = CvrOf(loan.RegistrationSubmitterVat),
            }
            : null;

    // A CVR is eight digits and never starts with 0, so a number outside that range is not one.
    private static string? CvrOf(int? vat) =>
        vat is >= 10_000_000 and <= 99_999_999 and var number
            ? number.ToString(CultureInfo.InvariantCulture)
            : null;

    // Null when either part is missing, so a rate without its contribution is never published as all-in.
    private static decimal? AllInRate(HousingLoan loan) =>
        loan.InterestRatePercent + loan.ContributionRatePercent is { } rate
            ? Rounded(rate, QuotedRateDecimals)
            : null;

    private static decimal Rounded(decimal value, int decimals) =>
        decimal.Round(value, decimals, MidpointRounding.AwayFromZero);

    // Ties round up. A term outside the contract's range is unreadable, so it becomes a Danish mortgage's full term.
    private static int? WholeYears(decimal? term) =>
        term is { } years
            ? Rounding.Nearest(years) switch
            {
                >= EnrichedPropertyRules.RegisteredLoanTermYearsMinimum
                    and <= EnrichedPropertyRules.RegisteredLoanTermYearsMaximum
                    and var whole => (int)whole,
                _ => FullMortgageTermYears,
            }
            : null;

    private static PropertyFacts FactsOf(HousingPropertyV3 property) =>
        new()
        {
            PublicValuation = property.LatestPropertyValuation,
            PublicValuationYear = YearOf(property.LatestValuationYear),
            LastPurchaseDate = property.CurrentPurchaseDate is { } purchaseDate ? DateOnly.FromDateTime(purchaseDate) : null,
            ConstructionYear = YearOf(property.BuildingConstructionYear),
        };

    // A year no date can hold, 0 included, is unknown, so the HubSpot write never builds a date from it.
    private static int? YearOf(double? year) => year is >= 1 and <= 9999 ? (int)year : null;

    private static ParsedAddress AddressPartsOf(HousingPropertyV3 property)
    {
        var stated = LeadingInteger(property.PostalCode);

        if (AddressText.ParseDisplayLine(property.Address) is { } fromText)
        {
            return new ParsedAddress(fromText.Street, stated ?? fromText.ZipCode, property.City ?? fromText.City);
        }

        if (AddressText.ParseSlug(property.AddressSlug) is { } fromSlug)
        {
            return new ParsedAddress(
                AddressText.TitleCase(fromSlug.Street),
                stated ?? fromSlug.ZipCode,
                property.City ?? fromSlug.City);
        }

        // Unconditional, the empty string included: an address opening with a comma publishes an empty
        // street rather than postcode and city in `street`. No recorded reason prefers this over a 502.
        var street = property.Address.Split(',')[0].Trim();

        return new ParsedAddress(street, stated ?? 0, property.City ?? string.Empty);
    }

    /// <summary>The provenance blob: provider, formula, signal, and the two values behind it.</summary>
    // The raw propertyType, narrowed like the label, so the blob and the published field agree on an
    // unknown type.
    private static Dictionary<string, JsonElement> ProvenanceOf(
        HousingPropertyV3 property,
        ValueSignal? signal) =>
        new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            [Provenance.Provider] = Text(PropertyValueSources.Raadtilbolig),
            [Provenance.FormulaVersion] = Text(EstimatedValue.FormulaVersion),
            [EnrichedProperty.EnrichmentDataSlugKey] = Text(property.AddressSlug),
            [Provenance.Signal] = Text(EstimatedValue.WireValue(signal)),
            [EnrichedProperty.EnrichmentDataPropertyTypeKey] = Text(PropertyTypes.Known(property.PropertyType)),
            [Provenance.TransferType] = Text(property.CurrentTransferType),
        };

    private static AddressSuggestion Suggestion(string slug, string displayLabel, ParsedAddress parsed) =>
        new(slug, displayLabel)
        {
            Address = parsed.Street,
            ZipCode = parsed.ZipCode,
            City = parsed.City,
        };

    private static JsonElement Text(string? value) => JsonSerializer.SerializeToElement(value);

    // An area outside the contract's bounds is published as unknown, because the client echoes it into a
    // request that would refuse it. For the tie rule, see EstimatedValue.
    private static int? WholeSquareMetres(double? area) =>
        area is { } metres
        && Math.Floor(metres + 0.5) is >= EnrichedPropertyRules.SquareMetersMinimum
            and <= EnrichedPropertyRules.SquareMetersMaximum and var whole
            ? (int)whole
            : null;

    /// <summary>
    /// The leading integer of <paramref name="text"/>, so <c>2300 København</c> reads as 2300. The
    /// provider sends a bare postcode; the tolerance has no recorded reason.
    /// </summary>
    /// <returns>The integer, or <c>null</c> where the text does not open with digits.</returns>
    private static int? LeadingInteger(string? text)
    {
        var digits = text?.TrimStart() ?? string.Empty;
        var end = 0;
        while (end < digits.Length && char.IsAsciiDigit(digits[end]))
        {
            end++;
        }

        return end > 0 && int.TryParse(digits[..end], CultureInfo.InvariantCulture, out var value) ? value : null;
    }
}
