using System.Text.Json;
using FinoboPlatform.Core.Modules.Address.Enrichment;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>The shapes the address tests build on.</summary>
internal static class AddressFixtures
{
    /// <summary>An enriched property that satisfies the contract in every respect.</summary>
    internal static EnrichedProperty Property(string address = "Njalsgade 21") => new()
    {
        Address = address,
        ZipCode = 2300,
        City = "København S",
        PropertyType = "Ejerlejlighed",
        SquareMeters = 92,
        EstimatedValue = 3_850_000,
        EstimatedValueSignal = PropertyValueSignals.Avm,
        BbrNumber = "100012345",
        EnrichmentData = Blob("provider", "raadtilbolig"),
        RegisteredLoans = [],
    };

    /// <summary>A registered loan as the mapper publishes it, with no variant, refinancing date, lender or CVR.</summary>
    internal static RegisteredLoan Loan(string category, decimal remainingDebt, decimal? interestRate, int? remainingTermYears) =>
        new()
        {
            Category = category,
            RemainingDebt = remainingDebt,
            InterestRate = interestRate,
            RemainingTermYears = remainingTermYears,
            RateType = null,
            VariableSubtype = null,
            RefinancingDate = null,
            Lender = null,
            LenderCvr = null,
            RegistrationSubmitterCvr = null,
        };

    /// <summary>A provenance blob of one string entry.</summary>
    internal static IReadOnlyDictionary<string, JsonElement> Blob(string key, string value) =>
        new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            [key] = JsonSerializer.SerializeToElement(value),
        };

    /// <summary>
    /// A provenance blob whose JSON serializes to exactly <paramref name="length"/>
    /// characters — <c>{"pad":"…"}</c> costs ten characters around the padding.
    /// </summary>
    internal static IReadOnlyDictionary<string, JsonElement> BlobOfJsonLength(int length) =>
        Blob("pad", new string('x', length - 10));
}
