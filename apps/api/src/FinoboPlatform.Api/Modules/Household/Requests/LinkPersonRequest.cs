using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Api.Modules.Person.Requests;
using FinoboPlatform.Core.Modules.Household;

// Public because the source generator behind AddValidation resolves only public types
// and skips an internal one with no diagnostic, which would leave the document
// publishing constraints nothing enforces. RequestDtoContractTests is the guard.
namespace FinoboPlatform.Api.Modules.Household.Requests;

/// <summary>
/// A new member of the caller's household. Only <c>is_child</c> is required — an empty body
/// plus <c>is_child</c> declares a placeholder, names and every other field null.
/// </summary>
public sealed class LinkPersonRequest : HouseholdPersonWrite
{
    /// <summary>Whether the new person is a child. The discriminator; chooses the cap and the GET array.</summary>
    [JsonPropertyName("is_child")]
    public required bool IsChild { get; set; }

    /// <summary>The discriminator rules: income and employment are adult-only, part-time is child-only.</summary>
    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
        {
            yield return result;
        }

        if (IsChild && EconomyPatch.Provided)
        {
            yield return new ValidationResult(HouseholdMessages.EconomyNotValidForChild, [nameof(Economy)]);
        }

        if (IsChild && (JobTitlePatch.Provided || HiredOnPatch.Provided))
        {
            yield return new ValidationResult(
                HouseholdMessages.EmploymentNotValidForChild,
                [nameof(JobTitle), nameof(HiredOn)]);
        }

        if (!IsChild && IsPartTimePatch.Provided)
        {
            yield return new ValidationResult(HouseholdMessages.IsPartTimeNotValidForAdult, [nameof(IsPartTime)]);
        }
    }

    /// <summary>The new member passed to the domain.</summary>
    internal HouseholdMember ToMember() =>
        new(
            IsChild,
            FirstName,
            LastName,
            DateOfBirth,
            JobTitle,
            HiredOn,
            Email,
            Phone,
            IsPartTime,
            EconomyPatch.Value?.GrossIncomeMonthly,
            EconomyPatch.Value?.NetIncomeMonthly);
}
