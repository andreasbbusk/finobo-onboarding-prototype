using FinoboPlatform.Core.Modules.Auth;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Auth;

/// <summary>The address shape the invite signup answers with.</summary>
public sealed class MaskedEmailTests
{
    [Theory]
    [InlineData("andreas@gmail.com", "a••••••@gmail.com")]
    [InlineData("ab@finobo.dk", "a•@finobo.dk")]
    [InlineData("first.last@sub.example.com", "f•••••••••@sub.example.com")]
    public void Keeps_the_first_character_and_the_domain_and_masks_the_rest(string email, string masked) =>
        Assert.Equal(masked, MaskedEmail.Of(email));

    [Fact]
    public void Masks_a_one_character_local_part_so_the_address_is_not_the_answer() =>
        Assert.Equal("•@finobo.dk", MaskedEmail.Of("a@finobo.dk"));

    [Theory]
    [InlineData("no-at-sign")]
    [InlineData("@finobo.dk")]
    public void Masks_everything_when_there_is_no_local_part_to_keep(string email) =>
        Assert.Equal(new string('•', email.Length), MaskedEmail.Of(email));
}
