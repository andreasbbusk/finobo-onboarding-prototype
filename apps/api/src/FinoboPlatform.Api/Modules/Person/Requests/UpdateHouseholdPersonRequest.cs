using System.ComponentModel.DataAnnotations;
using FinoboPlatform.Core.Modules.Household;

// Public because the source generator behind AddValidation resolves only public types
// and skips an internal one with no diagnostic, which would leave the document
// publishing constraints nothing enforces. RequestDtoContractTests is the guard.
namespace FinoboPlatform.Api.Modules.Person.Requests;

/// <summary>
/// A partial update of another household member's identity, employment and — on an adult —
/// nested <c>economy</c>. Send only the keys you want changed, at least one. An omitted key
/// skips; a JSON <c>null</c> clears the field. <c>economy</c> cannot be null — omit to skip,
/// send figures (including <c>0</c>) to set them. Email and phone are rejected when that
/// person already has a login; the caller's own stay on <c>PATCH /person</c>.
/// </summary>
public sealed class UpdateHouseholdPersonRequest : HouseholdPersonWrite
{
    /// <summary>What an empty patch is rejected with.</summary>
    internal const string EmptyPatchMessage = "At least one field must be provided";

    /// <summary>The at-least-one-key rule OpenAPI cannot express.</summary>
    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext))
        {
            yield return result;
        }

        if (!AnyFieldProvided())
        {
            yield return new ValidationResult(EmptyPatchMessage);
        }
    }

    /// <summary>The patch passed to the domain.</summary>
    internal HouseholdPersonPatch ToPatch() =>
        new()
        {
            FirstName = FirstNamePatch,
            LastName = LastNamePatch,
            DateOfBirth = DateOfBirthPatch,
            JobTitle = JobTitlePatch,
            HiredOn = HiredOnPatch,
            Email = EmailPatch,
            Phone = PhonePatch,
            IsPartTime = IsPartTimePatch,
            Economy = EconomyPatch.Value is { } economy
                ? new EconomyPatch(economy.GrossIncomeMonthlyPatch, economy.NetIncomeMonthlyPatch)
                : null,
        };
}
