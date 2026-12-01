using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Api.Modules.Calculators.Requests;
using FinoboPlatform.Api.Modules.Otp.Requests;
using FinoboPlatform.Api.OpenApi.Document;
using FinoboPlatform.Calculator.Arithmetic;
using FinoboPlatform.Calculator.Refinancing;
using FinoboPlatform.Core.HubSpotUpload;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Onboarding.Registration;
using CoreContracts = FinoboPlatform.Core.Contracts;

namespace FinoboPlatform.Api.Modules.Onboarding.Requests;

// Its own type, so neither route publishes a field it never reads: the postcode is the property's here.
// Its members carry [JsonPropertyOrder(1)] because the serializer writes them before the base's otherwise.

/// <summary>A case to calculate before an account exists, with who it is for and the property they confirmed.</summary>
public sealed class CalculateRefinancingRequest : RefinancingCalculatorFields
{
    // The proof carries only the phone, and no account exists yet to read an address from.
    /// <summary>The email address the contact step collected, at most 100 characters.</summary>
    [JsonPropertyName("email")]
    [JsonPropertyOrder(1)]
    [Required]
    [EmailAddress]
    [RegularExpression(CoreContracts.Email.Pattern)]
    [MaxLength(CoreContracts.LeadFieldLengths.Email)]
    public required string Email { get; set; }

    /// <summary>One to ten consent decisions; the calculation reaches HubSpot only with marketing consent.</summary>
    [JsonPropertyName("consents")]
    [JsonPropertyOrder(1)]
    [Required]
    [MinLength(1)]
    [MaxLength(CoreContracts.LeadFieldLengths.Consents)]
    public required IReadOnlyList<ContactConsentInput> Consents { get; set; }

    /// <summary>The property the caller confirmed, as <c>POST /address/enrich</c> returned it. Its <c>zipCode</c> is the one calculated with.</summary>
    [JsonPropertyName("property")]
    [JsonPropertyOrder(1)]
    [Required]
    public required EnrichedPropertyInput Property { get; set; }

    /// <summary>What the caller wants Finobo's help with, each kind at most once. Omitted, none.</summary>
    [JsonPropertyName("goals")]
    [JsonPropertyOrder(1)]
    public IReadOnlyList<GoalInput> Goals { get; set; } = [];

    /// <summary>How many adults and children live in the caller's household.</summary>
    [JsonPropertyName("household")]
    [JsonPropertyOrder(1)]
    [Required]
    public required HouseholdSizeInput Household { get; set; }

    /// <summary>The bank the household's adults use, exactly as <c>GET /onboarding/banks</c> names it. Omitted or not listed, none.</summary>
    [JsonPropertyName("bank")]
    [JsonPropertyOrder(1)]
    public string? Bank { get; set; }

    /// <summary>The household's fixed expenses, in kroner a month. Omitted, none.</summary>
    [JsonPropertyName("fixedMonthlyExpenses")]
    [JsonPropertyOrder(1)]
    [Range(0d, HouseholdFieldRules.MaxFixedMonthlyExpensesDkk)]
    [MaxDecimals(CoreContracts.DanishKroner.Decimals)]
    public decimal? FixedMonthlyExpenses { get; set; }

    /// <summary>Each adult's gross salary. Omitted or null, none.</summary>
    [JsonPropertyName("income")]
    [JsonPropertyOrder(1)]
    public HouseholdIncomeInput? Income { get; set; }

    /// <inheritdoc/>
    protected override int CalculationZipCode => Property.ZipCode;

    /// <summary>
    /// The base request's rules, plus the size of the property's provenance blob, each goal kind once and no second
    /// salary without a second adult.
    /// </summary>
    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext) =>
        base.Validate(validationContext)
            .Concat(Property?.ValidateEnrichmentData(nameof(Property)) ?? [])
            .Concat(GoalInput.ValidateDistinctKinds(Goals, nameof(Goals)))
            .Concat(HouseholdIncomeInput.ValidateAgainst(Income, Household, nameof(Income)));

    // Fresh loan ids: every calculation stores a new person, and a client's id sent twice would name another
    // person's loan, which save_onboarding_loans refuses.
    /// <summary>The case as the onboarding service stores it, valued at what was calculated with, each loan with its payment.</summary>
    internal OnboardingCase ToCase(RefinancingResult result) =>
        new(
            CalculatedProperty(),
            [.. Goals.Select(goal => goal.ToGoal())],
            [.. CalculatedLoans(result).Select(loan => loan with { Id = Guid.NewGuid() })]);

    // The case's only stored valuation, so it is the value the run took, not the provider's estimate.
    /// <summary>The property, its estimate replaced by the value and source calculated with.</summary>
    private EnrichedProperty CalculatedProperty()
    {
        var isUserInput = ValueSource == PropertyValueSources.UserInput;

        return Property.ToProperty() with
        {
            EstimatedValue = PropertyValue,
            EstimatedValueSignal = isUserInput ? null : ValueSource,
            EstimatedValueSource = isUserInput ? PropertyValueSources.UserInput : null,
        };
    }

    /// <summary>The calculation as the HubSpot upload takes it.</summary>
    internal CalculationSubmission ToCalculationSubmission(
        RefinancingResult result,
        PropertyFacts? facts,
        HouseholdEconomy economy) =>
        new()
        {
            Email = Email,
            Property = Property.ToProperty() with { Facts = facts },
            PropertyValue = PropertyValue,
            Loans = CalculatedLoans(result),
            Figures = RefinancingFigures.Of(result),
            Goals = [.. Goals.Select(goal => goal.ToGoal())],
            Adults = Household.Adults,
            Children = Household.Children,
            Economy = economy,
        };

    // The index cannot miss: the engine prices each request loan once, in order, and a payment model that does not
    // fails the calculation before this runs.
    /// <summary>The request's loans, each with what it costs each month today in whole kroner, as HubSpot and the stored case get them.</summary>
    private List<OnboardingLoan> CalculatedLoans(RefinancingResult result) =>
    [
        .. Loans.Select((loan, position) =>
            loan.ToLoan() with { MonthlyPayment = DisplayRounding.Nearest(result.Current.LoanMonthlyPayments[position]) }),
    ];
}
