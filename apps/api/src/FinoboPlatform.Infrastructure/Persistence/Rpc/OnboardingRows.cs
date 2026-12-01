using System.Text.Json.Serialization;
using FinoboPlatform.Calculator.Arithmetic;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Onboarding.Registration;

namespace FinoboPlatform.Infrastructure.Persistence.Rpc;

/// <summary>
/// The jsonb arguments the four onboarding functions read.
/// See <c>docs/api/reference/postgres-functions.md</c>.
/// </summary>
internal static class OnboardingRows
{
    /// <summary>
    /// <c>p_property</c> — the five columns the property insert selects. The valuation is
    /// not here: the function takes amount and provenance apart, and rejects one alone.
    /// </summary>
    internal static string Property(EnrichedProperty property)
    {
        ArgumentNullException.ThrowIfNull(property);

        return Serialize(new PropertyRow(
            property.Address,
            property.ZipCode,
            property.City,
            property.PropertyType,
            property.SquareMeters));
    }

    /// <summary><c>p_goals</c> — a non-empty array; the function refuses an empty one.</summary>
    internal static string Goals(IReadOnlyList<OnboardingGoal> goals)
    {
        ArgumentNullException.ThrowIfNull(goals);

        return Serialize(goals
            .Select(goal => new GoalRow(goal.Kind.WireValue(), goal.FreeText))
            .ToList());
    }

    /// <summary>
    /// <c>p_loans</c>: every row carries its id, the only thing that lines up the function's four scans of
    /// the recordset. The flat mortgage fields are read for a <c>realkredit</c> loan only.
    /// </summary>
    internal static string Loans(IReadOnlyList<OnboardingLoan> loans)
    {
        ArgumentNullException.ThrowIfNull(loans);

        return Serialize(loans
            .Select(loan => new LoanRow(
                loan.Id,
                loan.Category,
                loan.RemainingDebt,
                loan.InterestRate,
                loan.RemainingTermYears,
                loan.RateType,
                loan.Repayment,
                loan.Note,
                loan.VariableSubtype,
                loan.OtherVariableRateType,
                loan.RefinancingDate,

                // The column holds whole kroner, and create-account writes a stated payment as the customer typed it.
                loan.MonthlyPayment is { } payment ? DisplayRounding.Nearest(payment) : null))
            .ToList());
    }

    /// <summary><c>p_consents</c> — the two columns the consent-event insert selects.</summary>
    internal static string Consents(IReadOnlyList<OnboardingConsent> consents)
    {
        ArgumentNullException.ThrowIfNull(consents);

        return Serialize(consents
            .Select(consent => new ConsentRow(consent.ConsentType, consent.Granted))
            .ToList());
    }

    private static string Serialize<T>(T rows) => PersistenceJson.Serialize(rows);

    // jsonb_to_record(set) binds by key name, so a misspelled key is a silently NULL column, not an error.
    private sealed record PropertyRow(
        [property: JsonPropertyName("address")] string Address,
        [property: JsonPropertyName("zip_code")] int ZipCode,
        [property: JsonPropertyName("city")] string City,
        [property: JsonPropertyName("property_type")] string? PropertyType,
        [property: JsonPropertyName("square_meters")] int? SquareMeters);

    private sealed record GoalRow(
        [property: JsonPropertyName("kind")] string Kind,
        [property: JsonPropertyName("free_text")] string? FreeText);

    private sealed record LoanRow(
        [property: JsonPropertyName("id")] Guid Id,
        [property: JsonPropertyName("category")] string Category,
        [property: JsonPropertyName("remaining_debt")] decimal RemainingDebt,
        [property: JsonPropertyName("interest_rate")] decimal InterestRate,
        [property: JsonPropertyName("remaining_term_years")] int? RemainingTermYears,
        [property: JsonPropertyName("rate_type")] string? RateType,
        [property: JsonPropertyName("repayment")] string? Repayment,
        [property: JsonPropertyName("note")] string? Note,
        [property: JsonPropertyName("variable_subtype")] string? VariableSubtype,
        [property: JsonPropertyName("other_variable_rate_type")] string? OtherVariableRateType,
        [property: JsonPropertyName("refinancing_date")] DateOnly? RefinancingDate,
        [property: JsonPropertyName("monthly_payment")] decimal? MonthlyPayment);

    private sealed record ConsentRow(
        [property: JsonPropertyName("consent_type")] string ConsentType,
        [property: JsonPropertyName("granted")] bool Granted);
}
