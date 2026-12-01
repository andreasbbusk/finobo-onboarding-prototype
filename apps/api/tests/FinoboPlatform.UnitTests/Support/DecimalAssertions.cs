using Xunit;

namespace FinoboPlatform.UnitTests.Support;

/// <summary>Compares decimals that two computations round differently in their last digits.</summary>
internal static class DecimalAssertions
{
    /// <summary>Fails unless <paramref name="actual"/> is within a relative tolerance of <paramref name="expected"/>.</summary>
    internal static void RelativelyClose(decimal expected, decimal actual, decimal relativeTolerance) =>
        Assert.True(
            IsRelativelyClose(expected, actual, relativeTolerance),
            $"Expected {expected} within a relative {relativeTolerance}, but got {actual}.");

    /// <summary>Whether the two lie within a relative tolerance of <paramref name="expected"/>.</summary>
    internal static bool IsRelativelyClose(decimal expected, decimal actual, decimal relativeTolerance) =>
        Math.Abs(actual - expected) <= Math.Abs(expected) * relativeTolerance;
}
