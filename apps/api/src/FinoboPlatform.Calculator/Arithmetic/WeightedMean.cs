namespace FinoboPlatform.Calculator.Arithmetic;

/// <summary>The mean of a set of values, each counting in proportion to its weight.</summary>
public static class WeightedMean
{
    /// <summary>The weighted mean of the items' values.</summary>
    /// <returns>Null when the weights sum to zero or less, since nothing then carries any weight.</returns>
    public static decimal? Of<T>(IEnumerable<T> items, Func<T, decimal> value, Func<T, decimal> weight)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(weight);

        var weightedSum = 0m;
        var totalWeight = 0m;

        foreach (var item in items)
        {
            var itemWeight = weight(item);
            weightedSum += value(item) * itemWeight;
            totalWeight += itemWeight;
        }

        return totalWeight <= 0m ? null : weightedSum / totalWeight;
    }
}
