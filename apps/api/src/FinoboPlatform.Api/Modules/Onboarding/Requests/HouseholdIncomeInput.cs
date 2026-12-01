using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Api.OpenApi.Document;
using FinoboPlatform.Core.Contracts;
using FinoboPlatform.Core.Modules.Person;

namespace FinoboPlatform.Api.Modules.Onboarding.Requests;

/// <summary>What each adult in the caller's household earns.</summary>
public sealed class HouseholdIncomeInput
{
    private const string SecondSalaryWithoutSecondAdult =
        "income.secondAdultGrossMonthlySalary is refused where household.adults is 1";

    /// <summary>The caller's gross salary, in kroner a month. Omitted, none.</summary>
    [JsonPropertyName("firstAdultGrossMonthlySalary")]
    [Range(0d, PersonFieldRules.MaxIncomeMonthlyDkk)]
    [MaxDecimals(DanishKroner.Decimals)]
    public decimal? FirstAdultGrossMonthlySalary { get; set; }

    /// <summary>The second adult's gross salary, in kroner a month, refused where <c>household.adults</c> is 1. Omitted, none.</summary>
    [JsonPropertyName("secondAdultGrossMonthlySalary")]
    [Range(0d, PersonFieldRules.MaxIncomeMonthlyDkk)]
    [MaxDecimals(DanishKroner.Decimals)]
    public decimal? SecondAdultGrossMonthlySalary { get; set; }

    // Static rather than IValidatableObject, because the rule needs the household and only the request holds both.
    /// <summary>Refuses a second salary for a household of one adult, reported under the request's <paramref name="member"/>.</summary>
    internal static IEnumerable<ValidationResult> ValidateAgainst(
        HouseholdIncomeInput? income,
        HouseholdSizeInput? household,
        string member) =>
        income?.SecondAdultGrossMonthlySalary is not null && household?.Adults == 1
            ? [new ValidationResult(SecondSalaryWithoutSecondAdult, [$"{member}.{nameof(SecondAdultGrossMonthlySalary)}"])]
            : [];
}
