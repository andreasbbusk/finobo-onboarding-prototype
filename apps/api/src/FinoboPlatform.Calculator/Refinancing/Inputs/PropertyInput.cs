namespace FinoboPlatform.Calculator.Refinancing.Inputs;

/// <summary>The property the loans are secured on.</summary>
/// <exception cref="ArgumentOutOfRangeException">
/// The value is negative, an enum names no member, or the postcode lies outside 1000 to 9999.
/// </exception>
public sealed record PropertyInput(decimal Value, ValueSource ValueSource, int Postcode)
{
    /// <summary>The lowest Danish postcode accepted.</summary>
    public const int LowestPostcode = 1000;

    /// <summary>The highest Danish postcode accepted.</summary>
    public const int HighestPostcode = 9999;

    /// <summary>What the property is worth, in kroner; never negative.</summary>
    public decimal Value { get; } = InputRange.NotNegative(Value);

    /// <summary>Where the value came from.</summary>
    public ValueSource ValueSource { get; } = DefinedValue.Checked(ValueSource);

    /// <summary>The Danish postcode, such as 8000.</summary>
    public int Postcode { get; } = InputRange.Postcode(Postcode);
}
