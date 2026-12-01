using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.Modules.Onboarding.Registration;
using FinoboPlatform.Core.Modules.Person;

namespace FinoboPlatform.Api.Modules.Onboarding.Requests;

// Public because the source generator behind AddValidation resolves only public types
// and skips an internal one with no diagnostic, which would leave the document
// publishing constraints nothing enforces. RequestDtoContractTests is the guard.

/// <summary>The whole pre-account case, submitted with the phone-verified proof cookie.</summary>
public sealed class CreateAccountRequest : IValidatableObject
{
    /// <summary>What the caller failed to send when an estimate names neither its signal nor a correction.</summary>
    internal const string EstimatedValueUnattributed =
        "estimatedValue needs an estimatedValueSignal, or estimatedValueSource user_input";

    /// <summary>
    /// The address the caller confirmed, exactly as <c>POST /address/enrich</c> returned it,
    /// including the opaque <c>enrichmentData</c> blob.
    /// </summary>
    [JsonPropertyName("property")]
    [Required]
    public required EnrichedPropertyInput Property { get; set; }

    /// <summary>What the caller wants out of it, each kind at most once. May be empty — the goal step is skippable.</summary>
    [JsonPropertyName("goals")]
    [Required]
    public required IReadOnlyList<GoalInput> Goals { get; set; }

    /// <summary>
    /// The loans the case is about: at least one, and within each category's limit.
    /// </summary>
    [JsonPropertyName("loans")]
    [Required]
    [MinLength(LoanFieldRules.MinLoans)]
    [MaxLength(LoanFieldRules.MaxLoans)]
    public required IReadOnlyList<LoanInput> Loans { get; set; }

    /// <summary>Who the caller is, and the consents they gave.</summary>
    [JsonPropertyName("contact")]
    [Required]
    public required RegisterContactInput Contact { get; set; }

    /// <summary>A live household invite token. Omitted on an ordinary signup.</summary>
    // [MinLength] publishes minLength 1, matching the hand-written Zod. Trim first,
    // so a whitespace-only token is empty and fails that minimum.
    [JsonPropertyName("inviteToken")]
    [MinLength(1)]
    public string? InviteToken
    {
        get;
        set => field = value?.Trim();
    }

    /// <summary>
    /// How many adults and children the new household starts with. Omitted, one adult and no children;
    /// ignored with an <c>inviteToken</c>.
    /// </summary>
    [JsonPropertyName("household")]
    public HouseholdSizeInput Household { get; set; } = null!;

    /// <summary>
    /// The rules no published JSON Schema keyword enforces: the size of the provenance blob, an estimate that
    /// says where it came from, each goal kind once and each loan category within its limit.
    /// </summary>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var enrichmentDataError in Property?.ValidateEnrichmentData(nameof(Property)) ?? [])
        {
            yield return enrichmentDataError;
        }

        foreach (var goalsError in GoalInput.ValidateDistinctKinds(Goals, nameof(Goals)))
        {
            yield return goalsError;
        }

        foreach (var loansError in LoanFieldRules.ValidatePerCategory(Loans, nameof(Loans)))
        {
            yield return loansError;
        }

        // The valuation row is stored under this source, so an estimate without one is refused here
        // rather than by the database as a 500.
        if (Property is { EstimatedValue: not null } && ValueSources.Of(Property.ToProperty()) is null)
        {
            yield return new ValidationResult(
                EstimatedValueUnattributed,
                [$"{nameof(Property)}.{nameof(EnrichedPropertyInput.EstimatedValueSignal)}"]);
        }
    }

    /// <summary>The registration as the domain is told about it.</summary>
    // Safe to call only behind the validation filter, which is the only place it is
    // called from: the number is non-null by then, and so is every member the property
    // and contact records declare required.
    internal AccountRegistration ToRegistration()
    {
        var registration = new AccountRegistration(
            Property.ToProperty(),
            [.. Goals.Select(goal => goal.ToGoal())],
            [.. Loans.Select(loan => loan.ToLoan())],
            ContactOf(Contact),
            InviteToken);

        // Omitted, the household keeps the registration's own default size.
        return Household is null
            ? registration
            : registration with { Adults = Household.Adults, Children = Household.Children };
    }

    private static OnboardingContact ContactOf(RegisterContactInput contact) =>
        new(
            contact.FirstName,
            contact.LastName,
            contact.Email,
            contact.Phone,
            [.. contact.Consents.Select(consent =>
                new OnboardingConsent(consent.ConsentType.WireValue(), consent.Granted))]);
}
