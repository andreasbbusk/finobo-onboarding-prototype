using System.Text.Json;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Address.Search;
using FinoboPlatform.Core.Modules.Loans;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>
/// The address shapes these tests answer with. Danish throughout, because what
/// reaches the wire unescaped is a contract-pipeline guarantee.
/// </summary>
internal static class AddressSamples
{
    /// <summary>The slug every enrichment test asks for.</summary>
    internal const string Slug = "njalsgade-21-2300-kobenhavn-s";

    /// <summary>The CVR of the bank that submitted the sample's mortgage.</summary>
    internal const string MortgageSubmitterCvr = "64806815";

    /// <summary>One autocomplete match.</summary>
    internal static AddressSuggestion Suggestion { get; } = new(Slug, "Njalsgade 21, 2300 København S")
    {
        Address = "Njalsgade 21",
        ZipCode = 2300,
        City = "København S",
    };

    /// <summary>One enriched property, with the provenance the mapper produces.</summary>
    internal static EnrichedProperty Property { get; } = new()
    {
        Address = "Njalsgade 21",
        ZipCode = 2300,
        City = "København S",
        PropertyType = "Ejerlejlighed",
        SquareMeters = 92,
        EstimatedValue = 3_850_000,
        EstimatedValueSignal = PropertyValueSignals.Avm,
        BbrNumber = "100012345",
        EnrichmentData = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["provider"] = JsonSerializer.SerializeToElement("raadtilbolig"),
            ["formulaVersion"] = JsonSerializer.SerializeToElement("rtb-v1"),
            ["slug"] = JsonSerializer.SerializeToElement(Slug),
            ["signal"] = JsonSerializer.SerializeToElement("avm"),
        },
        RegisteredLoans =
        [
            new()
            {
                Category = LoanCategories.Mortgage,
                RemainingDebt = 2_400_000,
                InterestRate = 4.38m,
                RemainingTermYears = 26,
                RateType = LoanRateTypes.Variable,
                VariableSubtype = LoanVariableSubtypes.FKort,
                RefinancingDate = new DateOnly(2028, 1, 1),
                Lender = "Eksempel Realkredit",
                LenderCvr = "21832278",
                RegistrationSubmitterCvr = MortgageSubmitterCvr,
            },
            new()
            {
                Category = LoanCategories.BankLoan,
                RemainingDebt = 364_000,
                InterestRate = null,
                RemainingTermYears = null,
                RateType = null,
                VariableSubtype = null,
                RefinancingDate = null,
                Lender = null,
                LenderCvr = null,
                RegistrationSubmitterCvr = null,
            },
        ],
    };
}
