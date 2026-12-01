using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Core.Modules.Address.Enrichment;

namespace FinoboPlatform.Core.Modules.Calculators;

/// <summary>
/// The wire spelling of each <see cref="ValueSource"/>, which is also the
/// <c>property_value_source_check</c> value, and the way back.
/// </summary>
public static class ValueSources
{
    /// <summary>Every source, in the order the contract declares them.</summary>
    public static IReadOnlyList<ValueSource> All { get; } = Enum.GetValues<ValueSource>();

    /// <summary>The string the wire and <c>platform.property_value.source</c> both use.</summary>
    public static string WireValue(this ValueSource source) => source switch
    {
        ValueSource.Avm => PropertyValueSignals.Avm,
        ValueSource.LastSale => PropertyValueSignals.LastSale,
        ValueSource.PublicValuation => PropertyValueSignals.PublicValuation,
        ValueSource.UserInput => PropertyValueSources.UserInput,
        _ => throw new ArgumentOutOfRangeException(nameof(source), source, "Unmapped value source."),
    };

    /// <summary>The source <paramref name="wireValue"/> names.</summary>
    /// <returns><see langword="false"/> where it names none.</returns>
    public static bool TryParse(string? wireValue, out ValueSource source)
    {
        foreach (var candidate in All)
        {
            if (string.Equals(candidate.WireValue(), wireValue, StringComparison.Ordinal))
            {
                source = candidate;

                return true;
            }
        }

        source = default;

        return false;
    }

    // Throws rather than answering false: the check constraint admits nothing else, so an unknown
    // value means the code has fallen behind the schema, not that a client sent something wrong.
    /// <summary>The source a stored value names.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value names no source.</exception>
    public static ValueSource Parse(string wireValue) =>
        TryParse(wireValue, out var source)
            ? source
            : throw new ArgumentOutOfRangeException(nameof(wireValue), wireValue, "Unknown value source.");

    /// <summary>Where a submitted property's estimate came from: the customer's correction, else the provider's rung.</summary>
    /// <returns><see langword="null"/> where it carries no estimate, or an estimate with no known source.</returns>
    public static ValueSource? Of(EnrichedProperty property)
    {
        ArgumentNullException.ThrowIfNull(property);

        if (property.EstimatedValue is null)
        {
            return null;
        }

        if (property.EstimatedValueSource == PropertyValueSources.UserInput)
        {
            return ValueSource.UserInput;
        }

        // Narrowed to the rungs first: user_input is a source but never a signal.
        return property.EstimatedValueSignal is { } signal
            && PropertyValueSignals.All.Contains(signal)
            && TryParse(signal, out var rung)
                ? rung
                : null;
    }
}
