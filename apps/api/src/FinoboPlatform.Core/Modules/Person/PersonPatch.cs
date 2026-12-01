using FinoboPlatform.Core.Primitives;

namespace FinoboPlatform.Core.Modules.Person;

/// <summary>
/// A partial update of exactly the five columns <c>authenticated</c> holds an update grant on. A
/// sixth field here would be refused by Postgres with <c>42501</c> rather than written.
/// </summary>
public sealed record PersonPatch
{
    /// <summary>Given name; never null when provided.</summary>
    public PatchValue<string?> FirstName { get; init; }

    /// <summary>Family name; never null when provided.</summary>
    public PatchValue<string?> LastName { get; init; }

    /// <summary>Street address; null clears it.</summary>
    public PatchValue<string?> Address { get; init; }

    /// <summary>Danish postcode; null clears it.</summary>
    public PatchValue<int?> ZipCode { get; init; }

    /// <summary>Town; null clears it.</summary>
    public PatchValue<string?> City { get; init; }
}
