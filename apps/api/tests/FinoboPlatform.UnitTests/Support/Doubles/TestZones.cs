using FinoboPlatform.Calculator.Refinancing.Inputs;
using Xunit;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>The zone uplifts the refinancing tests build on.</summary>
internal static class TestZones
{
    /// <summary>The approved spec's zones: 13 % in the four largest cities' postcodes, 8 % everywhere else.</summary>
    internal static ZoneUplifts Approved { get; } =
        new(13m, 8m, [new(1000, 2999), new(5000, 5270), new(8000, 8270), new(9000, 9220)]);

    /// <summary>Each value source, and whether its value takes the zone's uplift.</summary>
    public static TheoryData<ValueSource, bool> UpliftBySource => new()
    {
        { ValueSource.Avm, false },
        { ValueSource.LastSale, false },
        { ValueSource.PublicValuation, false },
        { ValueSource.UserInput, true },
    };
}
