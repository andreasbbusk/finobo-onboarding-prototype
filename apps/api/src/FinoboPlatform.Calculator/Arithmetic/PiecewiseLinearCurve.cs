namespace FinoboPlatform.Calculator.Arithmetic;

/// <summary>A curve through a set of points: linear between them, flat beyond the first and the last.</summary>
public sealed class PiecewiseLinearCurve
{
    private readonly CurvePoint[] _points;

    private readonly decimal _valueWhenEmpty;

    /// <summary>A curve through the points, given in any order.</summary>
    /// <param name="valueWhenEmpty">The value everywhere when there are no points.</param>
    /// <exception cref="ArgumentException">Two points share an X.</exception>
    public PiecewiseLinearCurve(IEnumerable<CurvePoint> points, decimal valueWhenEmpty)
    {
        ArgumentNullException.ThrowIfNull(points);

        _points = [.. points.OrderBy(point => point.X)];
        _valueWhenEmpty = valueWhenEmpty;

        // Two values at one X leave the curve undefined there, so the table is refused rather than read.
        if (RepeatedX(_points) is { } repeated)
        {
            throw new ArgumentException($"The curve lists X = {repeated} more than once.", nameof(points));
        }
    }

    /// <summary>The curve's value at <paramref name="x"/>.</summary>
    public decimal ValueAt(decimal x)
    {
        if (_points.Length == 0)
        {
            return _valueWhenEmpty;
        }

        var upper = Array.FindIndex(_points, point => point.X >= x);

        if (upper < 0)
        {
            return _points[^1].Y;
        }

        return upper == 0 || _points[upper].X == x
            ? _points[upper].Y
            : Interpolated(_points[upper - 1], _points[upper], x);
    }

    private static decimal? RepeatedX(CurvePoint[] sortedPoints)
    {
        for (var index = 1; index < sortedPoints.Length; index++)
        {
            if (sortedPoints[index].X == sortedPoints[index - 1].X)
            {
                return sortedPoints[index].X;
            }
        }

        return null;
    }

    private static decimal Interpolated(CurvePoint lower, CurvePoint upper, decimal x) =>
        lower.Y + ((x - lower.X) / (upper.X - lower.X) * (upper.Y - lower.Y));
}
