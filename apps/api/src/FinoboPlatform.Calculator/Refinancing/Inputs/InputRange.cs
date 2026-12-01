using System.Runtime.CompilerServices;
using FinoboPlatform.Calculator.Arithmetic;

namespace FinoboPlatform.Calculator.Refinancing.Inputs;

/// <summary>Refuses an input outside the range it must lie in, naming the input the caller passed.</summary>
internal static class InputRange
{
    /// <summary>The value itself, once it is known not to be negative.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    internal static decimal NotNegative(
        decimal value,
        [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        // ThrowIfNegative reads a decimal's sign bit, so it refuses -0, and its message carries the amount.
        if (value < 0m)
        {
            throw new ArgumentOutOfRangeException(paramName, "The value must be zero or more.");
        }

        return value;
    }

    /// <summary>The value itself, once it is known to lie from <paramref name="lowest"/> to <paramref name="highest"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value lies outside the range.</exception>
    internal static T Within<T>(
        T value,
        T lowest,
        T highest,
        [CallerArgumentExpression(nameof(value))] string? paramName = null)
        where T : IComparable<T>
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(value, lowest, paramName);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, highest, paramName);

        return value;
    }

    /// <summary>The percent itself, once it is known to lie from 0 to 100.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The percent is below 0 or above 100.</exception>
    internal static decimal Percentage(
        decimal percent,
        [CallerArgumentExpression(nameof(percent))] string? paramName = null) =>
        Within(percent, 0m, Percent.Whole, paramName);

    /// <summary>The percent itself, once it is known to lie above 0 and at most 100.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The percent is 0 or less, or above 100.</exception>
    internal static decimal PositivePercentage(
        decimal percent,
        [CallerArgumentExpression(nameof(percent))] string? paramName = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(percent, paramName);

        return Percentage(percent, paramName);
    }

    /// <summary>The postcode itself, once it is known to be a Danish one.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The postcode lies outside 1000 to 9999.</exception>
    internal static int Postcode(
        int postcode,
        [CallerArgumentExpression(nameof(postcode))] string? paramName = null) =>
        Within(postcode, PropertyInput.LowestPostcode, PropertyInput.HighestPostcode, paramName);
}
