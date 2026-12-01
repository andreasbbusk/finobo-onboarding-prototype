using FinoboPlatform.Infrastructure.Sms;
using Xunit;

namespace FinoboPlatform.UnitTests.Sms;

/// <summary>
/// What a recipient looks like in a development log line: the last two characters and
/// nothing else, so a log line cannot identify the person it is about.
/// </summary>
public sealed class MaskedPhoneTests
{
    [Theory]
    [InlineData("+4522334455", "*********55")]
    [InlineData("45", "**")]
    [InlineData("4", "**")]
    [InlineData("", "**")]
    [InlineData("455", "*55")]
    public void Keeps_the_last_two_characters_and_nothing_else(string phone, string expected) =>
        Assert.Equal(expected, MaskedPhone.Of(phone));
}
