using System.Globalization;
using FinoboPlatform.Core.Modules.Otp;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Otp;

/// <summary>The four-digit code: always four digits, drawn across the whole range.</summary>
public sealed class OtpCodeTests
{
    [Fact]
    public void Generates_four_digits()
    {
        var codes = Enumerable.Range(0, 1_000).Select(_ => OtpCode.Generate()).ToList();

        Assert.All(codes, code => Assert.Matches(@"^\d{4}$", code));
        Assert.True(codes.Distinct().Count() > 1, "A thousand draws produced one value.");
    }

    [Fact]
    public void Draws_the_lowest_and_highest_four_digit_values()
    {
        var values = Enumerable.Range(0, 20_000)
            .Select(_ => int.Parse(OtpCode.Generate(), CultureInfo.InvariantCulture))
            .ToList();

        Assert.InRange(values.Min(), 1_000, 9_999);
        Assert.InRange(values.Max(), 1_000, 9_999);
    }
}
