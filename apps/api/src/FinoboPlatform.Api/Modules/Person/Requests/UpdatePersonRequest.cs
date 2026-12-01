using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.Contracts;
using FinoboPlatform.Core.Modules.Person;
using FinoboPlatform.Core.Primitives;

// Public because the source generator behind AddValidation resolves only public types
// and skips an internal one with no diagnostic, which would leave the document
// publishing constraints nothing enforces. RequestDtoContractTests is the guard.
namespace FinoboPlatform.Api.Modules.Person.Requests;

/// <summary>
/// A partial update of the caller's editable profile fields. Send only the keys you want
/// changed, at least one. A null clears a nullable column and is rejected elsewhere.
/// </summary>
public sealed class UpdatePersonRequest : IValidatableObject
{
    /// <summary>What an empty patch is rejected with.</summary>
    internal const string EmptyPatchMessage = "At least one field must be provided";

    /// <summary>What a field sent as null is rejected with, where null is not a legal value.</summary>
    internal const string NotNullableMessage = "must not be null";

    /// <summary>Given name, 1 to 120 characters. Cannot be cleared.</summary>
    [JsonPropertyName("first_name")]
    [StringLength(PersonName.MaximumLength, MinimumLength = PersonName.MinimumLength)]
    // Every setter does two things that look incidental and are not. It records that
    // the payload named the field — System.Text.Json calls a setter only for a property
    // the payload actually names, which is how absent is told from explicitly null. And
    // it trims, because Zod trims *before* applying the length bounds, so trimming
    // after validation would let three spaces satisfy MinimumLength and store "".
    public string FirstName
    {
        get;
        set
        {
            field = Trimmed(value)!;
            FirstNameProvided = true;
        }
    } = null!;

    /// <summary>Family name, 1 to 120 characters. Cannot be cleared.</summary>
    [JsonPropertyName("last_name")]
    [StringLength(PersonName.MaximumLength, MinimumLength = PersonName.MinimumLength)]
    public string LastName
    {
        get;
        set
        {
            field = Trimmed(value)!;
            LastNameProvided = true;
        }
    } = null!;

    /// <summary>Street address, at most 255 characters. Send null to clear it.</summary>
    [JsonPropertyName("address")]
    // [MaxLength] and not [StringLength]: the latter also publishes a minLength of 0,
    // which the contract does not have.
    [MaxLength(PersonFieldRules.AddressMaximumLength)]
    public string? Address
    {
        get;
        set
        {
            field = Trimmed(value);
            AddressProvided = true;
        }
    }

    /// <summary>Danish postcode, 1000 to 9999. Send null to clear it.</summary>
    [JsonPropertyName("zip_code")]
    [Range(PersonFieldRules.ZipCodeMinimum, PersonFieldRules.ZipCodeMaximum)]
    public int? ZipCode
    {
        get;
        set
        {
            field = value;
            ZipCodeProvided = true;
        }
    }

    /// <summary>Town, at most 120 characters. Send null to clear it.</summary>
    [JsonPropertyName("city")]
    [MaxLength(PersonFieldRules.CityMaximumLength)]
    public string? City
    {
        get;
        set
        {
            field = Trimmed(value);
            CityProvided = true;
        }
    }

    /// <summary>Whether the payload named <c>first_name</c> at all.</summary>
    [JsonIgnore]
    internal bool FirstNameProvided { get; private set; }

    /// <summary>Whether the payload named <c>last_name</c> at all.</summary>
    [JsonIgnore]
    internal bool LastNameProvided { get; private set; }

    /// <summary>Whether the payload named <c>address</c> at all.</summary>
    [JsonIgnore]
    internal bool AddressProvided { get; private set; }

    /// <summary>Whether the payload named <c>zip_code</c> at all.</summary>
    [JsonIgnore]
    internal bool ZipCodeProvided { get; private set; }

    /// <summary>Whether the payload named <c>city</c> at all.</summary>
    [JsonIgnore]
    internal bool CityProvided { get; private set; }

    /// <summary>The two rules OpenAPI cannot express: at least one field, and no illegal null.</summary>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!Any())
        {
            yield return new ValidationResult(EmptyPatchMessage);
        }

        // The two arms below are unreachable through HTTP: RespectNullableAnnotations is
        // on, so System.Text.Json refuses an explicit null for a non-nullable property
        // before anything binds. Kept rather than deleted because dropping them changes
        // this DTO's shape for any non-HTTP caller, which is a separate decision.
        if (FirstNameProvided && FirstName is null)
        {
            yield return new ValidationResult(NotNullableMessage, [nameof(FirstName)]);
        }

        if (LastNameProvided && LastName is null)
        {
            yield return new ValidationResult(NotNullableMessage, [nameof(LastName)]);
        }
    }

    /// <summary>The patch as the domain sees it: which fields were sent, and what they carried.</summary>
    internal PersonPatch ToPatch() => new()
    {
        FirstName = Field<string?>(FirstNameProvided, FirstName),
        LastName = Field<string?>(LastNameProvided, LastName),
        Address = Field(AddressProvided, Address),
        ZipCode = Field(ZipCodeProvided, ZipCode),
        City = Field(CityProvided, City),
    };

    private static PatchValue<T> Field<T>(bool provided, T value) =>
        provided ? new PatchValue<T>(true, value) : default;

    private static string? Trimmed(string? value) => value?.Trim();

    private bool Any() =>
        FirstNameProvided || LastNameProvided || AddressProvided || ZipCodeProvided || CityProvided;
}
