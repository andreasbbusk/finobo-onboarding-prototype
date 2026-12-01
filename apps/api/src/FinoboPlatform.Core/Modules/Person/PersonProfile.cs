namespace FinoboPlatform.Core.Modules.Person;

// Named properties and not a positional record: six of the eight members are strings, so
// transposing FirstName with LastName — or Email with Phone — compiles and returns the wrong PII.
/// <summary>The caller's <c>platform.person</c> row, as the API reads and returns it.</summary>
public sealed record PersonProfile
{
    /// <summary>The person id every domain row hangs off.</summary>
    public required Guid Id { get; init; }

    /// <summary>Given name.</summary>
    public required string? FirstName { get; init; }

    /// <summary>Family name.</summary>
    public required string? LastName { get; init; }

    /// <summary>Street address.</summary>
    public required string? Address { get; init; }

    /// <summary>Danish postcode.</summary>
    public required int? ZipCode { get; init; }

    /// <summary>Town.</summary>
    public required string? City { get; init; }

    /// <summary>Written by the account's own flows; not editable through this endpoint.</summary>
    public required string? Email { get; init; }

    /// <summary>Written by the account's own flows; not editable through this endpoint.</summary>
    public required string? Phone { get; init; }
}
