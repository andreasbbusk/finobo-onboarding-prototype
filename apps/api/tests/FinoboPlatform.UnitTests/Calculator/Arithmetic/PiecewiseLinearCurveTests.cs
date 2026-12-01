using FinoboPlatform.Calculator.Arithmetic;
using Xunit;

namespace FinoboPlatform.UnitTests.Calculator.Arithmetic;

// Every lookup follows by hand from its table: linear between the listed points, flat beyond the ends.
public sealed class PiecewiseLinearCurveTests
{
    private const decimal Par = 100m;

    private static readonly CurvePoint[] FivePoints =
        [new(1m, 80m), new(2m, 88m), new(3m, 94m), new(4m, 99m), new(5m, 102m)];

    private static readonly CurvePoint[] EightPoints =
    [
        new(0.5m, 72.17m), new(1.0m, 78.75m), new(1.5m, 81.80m), new(2.0m, 86.55m),
        new(2.5m, 90.48m), new(3.0m, 94.45m), new(3.5m, 97.70m), new(4.0m, 100m),
    ];

    private static readonly CurvePoint[] UnsortedFourPoints =
        [new(3m, 94.45m), new(1m, 78.75m), new(4m, 100m), new(0.5m, 72.17m)];

    private static readonly CurvePoint[] ThreePoints = [new(1m, 95m), new(3m, 98m), new(5m, 100m)];

    public static TheoryData<decimal, decimal> FivePointLookups => new()
    {
        { 0.5m, 80m },
        { 1m, 80m },
        { 1.5m, 84m },
        { 2.25m, 89.5m },
        { 4m, 99m },
        { 4.9m, 101.7m },
        { 6m, 102m },
    };

    public static TheoryData<decimal, decimal> EightPointLookups => new()
    {
        { 2.0m, 86.55m },
        { 0.5m, 72.17m },
        { 0.1m, 72.17m },
        { 4.0m, 100m },
        { 5.0m, 100m },
        { 1.2m, 79.97m },
        { 1.25m, 80.275m },
    };

    [Theory]
    [MemberData(nameof(FivePointLookups))]
    public void Reads_the_five_point_table_linearly_inside_and_flat_outside(decimal x, decimal expected) =>
        Assert.Equal(expected, new PiecewiseLinearCurve(FivePoints, Par).ValueAt(x));

    [Theory]
    [MemberData(nameof(EightPointLookups))]
    public void Reads_the_eight_point_table_linearly_inside_and_flat_outside(decimal x, decimal expected) =>
        Assert.Equal(expected, new PiecewiseLinearCurve(EightPoints, Par).ValueAt(x));

    [Fact]
    public void Sorts_an_unsorted_table_before_interpolating_so_2_lies_between_1_and_3() =>
        Assert.Equal(86.60m, new PiecewiseLinearCurve(UnsortedFourPoints, Par).ValueAt(2.0m));

    [Fact]
    public void Reads_the_three_point_table_at_a_point_and_between_two()
    {
        var curve = new PiecewiseLinearCurve(ThreePoints, Par);

        Assert.Equal(98m, curve.ValueAt(3m));
        Assert.Equal(99m, curve.ValueAt(4m));
    }

    [Fact]
    public void A_single_point_holds_its_value_on_both_sides()
    {
        var curve = new PiecewiseLinearCurve([new CurvePoint(3m, 97m)], Par);

        Assert.Equal([97m, 97m, 97m], [curve.ValueAt(1m), curve.ValueAt(3m), curve.ValueAt(9m)]);
    }

    [Fact]
    public void A_table_that_lists_one_x_twice_is_refused_even_spelled_differently_and_unsorted()
    {
        CurvePoint[] repeated = [new(3m, 94m), new(2m, 88m), new(1m, 80m), new(2.0m, 90m)];

        var refusal = Assert.Throws<ArgumentException>(() => new PiecewiseLinearCurve(repeated, Par));

        Assert.Equal("points", refusal.ParamName);
    }

    [Fact]
    public void A_table_that_lists_one_point_twice_is_refused() =>
        Assert.Throws<ArgumentException>(() => new PiecewiseLinearCurve([new(2m, 88m), new(2m, 88m)], Par));

    [Fact]
    public void An_empty_curve_answers_the_callers_value_everywhere()
    {
        var curve = new PiecewiseLinearCurve([], 42m);

        Assert.Equal([42m, 42m], [curve.ValueAt(0m), curve.ValueAt(4m)]);
    }
}
