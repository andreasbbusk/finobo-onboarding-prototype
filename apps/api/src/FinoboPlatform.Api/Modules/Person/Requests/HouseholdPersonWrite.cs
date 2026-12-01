using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Person;
using FinoboPlatform.Core.Primitives;
using CoreContracts = FinoboPlatform.Core.Contracts;

// Public because the source generator behind AddValidation resolves only public types
// and skips an internal one with no diagnostic, which would leave the document
// publishing constraints nothing enforces. RequestDtoContractTests is the guard.
namespace FinoboPlatform.Api.Modules.Person.Requests;

/// <summary>
/// Identity and employment a household-member write can name. Income is nested
/// <c>economy</c>. Link adds <c>is_child</c>; patch requires at least one of these keys.
/// </summary>
public abstract class HouseholdPersonWrite : IValidatableObject
{
    /// <summary>Given name, at most 120 characters. Omit to skip; send null to clear.</summary>
    [JsonPropertyName("first_name")]
    // [MaxLength] and not [StringLength]: the latter also publishes a minLength of 0,
    // which the contract does not have.
    [MaxLength(PersonFieldRules.NameMaximumLength)]
    public string? FirstName
    {
        get => FirstNamePatch.Value;
        set => FirstNamePatch = Present(Trimmed(value));
    }

    /// <summary>Family name, at most 120 characters. Omit to skip; send null to clear.</summary>
    [JsonPropertyName("last_name")]
    [MaxLength(PersonFieldRules.NameMaximumLength)]
    public string? LastName
    {
        get => LastNamePatch.Value;
        set => LastNamePatch = Present(Trimmed(value));
    }

    /// <summary>Date of birth. Omit to skip; send null to clear.</summary>
    [JsonPropertyName("date_of_birth")]
    public DateOnly? DateOfBirth
    {
        get => DateOfBirthPatch.Value;
        set => DateOfBirthPatch = Present(value);
    }

    /// <summary>Job title, at most 120 characters. Refused on a child. Omit to skip; send null to clear.</summary>
    [JsonPropertyName("job_title")]
    [MaxLength(PersonFieldRules.JobTitleMaximumLength)]
    public string? JobTitle
    {
        get => JobTitlePatch.Value;
        set => JobTitlePatch = Present(Trimmed(value));
    }

    /// <summary>Start date of the current job. Refused on a child. Omit to skip; send null to clear.</summary>
    [JsonPropertyName("hired_on")]
    public DateOnly? HiredOn
    {
        get => HiredOnPatch.Value;
        set => HiredOnPatch = Present(value);
    }

    // Both attributes, and neither is redundant: [EmailAddress] is what publishes
    // format: email, and the pattern is what makes the server as strict as z.email(),
    // which the attribute alone is not — it accepts a@b and a@b.dk.
    /// <summary>Email. Omit to skip; send null to clear.</summary>
    [JsonPropertyName("email")]
    [EmailAddress]
    [RegularExpression(CoreContracts.Email.Pattern)]
    public string? Email
    {
        get => EmailPatch.Value;
        set => EmailPatch = Present(Trimmed(value));
    }

    /// <summary>Mobile number in canonical E.164. Omit to skip; send null to clear.</summary>
    [JsonPropertyName("phone")]
    [RegularExpression(CoreContracts.DanishPhone.E164Pattern)]
    public string? Phone
    {
        get => PhonePatch.Value;
        set => PhonePatch = Present(Trimmed(value));
    }

    /// <summary>
    /// Current income, adult only. History is GET-only. Omit to skip; do not send null.
    /// </summary>
    [JsonPropertyName("economy")]
    public EconomyWrite Economy
    {
        // No initializer: it would call this setter and mark an omitted economy as sent.
        // The non-nullable type refuses JSON null. An omitted key leaves field null, so
        // callers read EconomyPatch instead of this getter.
        get => field!;
        set
        {
            field = value;
            EconomyPatch = Present<EconomyWrite?>(value);
        }
    }

    /// <summary>
    /// Whether the child lives with the caller part time. Child-only. On a new child,
    /// omitted means false.
    /// </summary>
    [JsonPropertyName("is_part_time")]
    public bool IsPartTime
    {
        get => IsPartTimePatch.Value;
        set => IsPartTimePatch = Present(value);
    }

    /// <summary>The <c>first_name</c> the payload carried, absent when the key was omitted.</summary>
    [JsonIgnore]
    private protected PatchValue<string?> FirstNamePatch { get; private set; }

    /// <summary>The <c>last_name</c> the payload carried, absent when the key was omitted.</summary>
    [JsonIgnore]
    private protected PatchValue<string?> LastNamePatch { get; private set; }

    /// <summary>The <c>date_of_birth</c> the payload carried, absent when the key was omitted.</summary>
    [JsonIgnore]
    private protected PatchValue<DateOnly?> DateOfBirthPatch { get; private set; }

    /// <summary>The <c>job_title</c> the payload carried, absent when the key was omitted.</summary>
    [JsonIgnore]
    private protected PatchValue<string?> JobTitlePatch { get; private set; }

    /// <summary>The <c>hired_on</c> the payload carried, absent when the key was omitted.</summary>
    [JsonIgnore]
    private protected PatchValue<DateOnly?> HiredOnPatch { get; private set; }

    /// <summary>The <c>email</c> the payload carried, absent when the key was omitted.</summary>
    [JsonIgnore]
    private protected PatchValue<string?> EmailPatch { get; private set; }

    /// <summary>The <c>phone</c> the payload carried, absent when the key was omitted.</summary>
    [JsonIgnore]
    private protected PatchValue<string?> PhonePatch { get; private set; }

    /// <summary>The <c>economy</c> object the payload carried, absent when the key was omitted.</summary>
    [JsonIgnore]
    private protected PatchValue<EconomyWrite?> EconomyPatch { get; private set; }

    /// <summary>The <c>is_part_time</c> the payload carried, absent when the key was omitted.</summary>
    [JsonIgnore]
    private protected PatchValue<bool> IsPartTimePatch { get; private set; }

    /// <summary>The nested income rules OpenAPI cannot express.</summary>
    public virtual IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (EconomyPatch.Value is { } economy)
        {
            foreach (var result in economy.Validate(validationContext))
            {
                yield return result;
            }
        }
    }

    /// <summary>Whether the payload named any field in this bag.</summary>
    private protected bool AnyFieldProvided() =>
        FirstNamePatch.Provided
        || LastNamePatch.Provided
        || DateOfBirthPatch.Provided
        || JobTitlePatch.Provided
        || HiredOnPatch.Provided
        || EmailPatch.Provided
        || PhonePatch.Provided
        || EconomyPatch.Provided
        || IsPartTimePatch.Provided;

    // The serializer calls a setter only for a key the payload names, so this is present
    // for both a value and an explicit null, and absent when the key was left out.
    private static PatchValue<T> Present<T>(T value) => new(true, value);

    private static string? Trimmed(string? value) => value?.Trim();
}
