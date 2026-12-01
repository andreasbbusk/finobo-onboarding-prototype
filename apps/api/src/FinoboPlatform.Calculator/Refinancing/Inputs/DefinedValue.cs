using System.Runtime.CompilerServices;

namespace FinoboPlatform.Calculator.Refinancing.Inputs;

/// <summary>Refuses an enum value that names none of its members, such as a cast from a stray number.</summary>
internal static class DefinedValue
{
    /// <summary>The value itself, once it is known to name a member.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value names no member.</exception>
    internal static TEnum Checked<TEnum>(
        TEnum value,
        [CallerArgumentExpression(nameof(value))] string? paramName = null)
        where TEnum : struct, Enum =>
        Enum.IsDefined(value)
            ? value
            : throw new ArgumentOutOfRangeException(paramName, value, $"{value} is not a {typeof(TEnum).Name}.");
}
