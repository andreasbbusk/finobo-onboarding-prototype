namespace FinoboPlatform.Core.Modules.Person;

/// <summary>
/// The bounds a person write must satisfy. Held once, here, so the profile patch,
/// the household-member write, and the income figures reference a name rather than
/// repeating the number.
/// </summary>
public static class PersonFieldRules
{
    /// <summary>Shortest given or family name the profile patch accepts, after trimming.</summary>
    public const int NameMinimumLength = 1;

    /// <summary>Longest given or family name the API accepts, after trimming.</summary>
    public const int NameMaximumLength = 120;

    /// <summary>Longest street line the API accepts, after trimming.</summary>
    public const int AddressMaximumLength = 255;

    /// <summary>Longest town name the API accepts, after trimming.</summary>
    public const int CityMaximumLength = 120;

    /// <summary>Lowest Danish postcode.</summary>
    public const int ZipCodeMinimum = 1000;

    /// <summary>Highest Danish postcode.</summary>
    public const int ZipCodeMaximum = 9999;

    /// <summary>Longest job title the API accepts, after trimming.</summary>
    public const int JobTitleMaximumLength = 120;

    /// <summary>
    /// Youngest age at which a person is treated as an adult. <c>is_eighteen_or_above</c>
    /// is derived from this.
    /// </summary>
    public const int AdultAgeYears = 18;

    /// <summary>
    /// The largest monthly income figure, gross or net, a person may record.
    /// An <c>int</c> because <c>[Range]</c> cannot take a <c>decimal</c> argument; the
    /// figures themselves are <c>decimal</c>.
    /// </summary>
    public const int MaxIncomeMonthlyDkk = 10_000_000;

    /// <summary>How long a different pair rewrites the latest income row. Its <c>created_at</c> stays.</summary>
    public static readonly TimeSpan IncomeCorrectionWindow = TimeSpan.FromDays(5);
}
