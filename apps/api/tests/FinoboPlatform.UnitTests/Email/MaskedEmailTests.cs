using FinoboPlatform.Core.Email;
using Xunit;

namespace FinoboPlatform.UnitTests.Email;

/// <summary>What the current-address mail shows of the new address.</summary>
public sealed class MaskedEmailTests
{
    [Theory]
    [InlineData("rene@finobo.dk", "r***@finobo.dk")]
    [InlineData("r@finobo.dk", "r***@finobo.dk")]
    public void Keeps_the_first_character_and_the_whole_domain(string address, string expected) =>
        Assert.Equal(expected, MaskedEmail.Of(address));

    [Theory]
    [InlineData("@finobo.dk")]
    [InlineData("no-address")]
    public void Refuses_an_address_with_nothing_before_its_at(string address) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => MaskedEmail.Of(address));
}
