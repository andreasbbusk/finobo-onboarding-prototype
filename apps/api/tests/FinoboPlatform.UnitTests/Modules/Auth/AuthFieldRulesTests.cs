using FinoboPlatform.Core.Modules.Auth;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Auth;

/// <summary>The mirrored tenant password rule at its boundaries (D155).</summary>
public sealed class AuthFieldRulesTests
{
    [Theory]
    [InlineData("lower, upper and digit", "Sommer1x")]
    [InlineData("lower, upper and symbol", "Sommer-x")]
    [InlineData("lower, digit and symbol", "sommer1-")]
    [InlineData("upper, digit and symbol", "SOMMER1-")]
    [InlineData("all four", "Sommerfugl1-")]
    [InlineData("a space, which the tenant counts as a symbol", "Sommer 1x")]
    public void Accepts_a_password_carrying_three_of_the_four_classes(string _, string password) =>
        Assert.True(AuthFieldRules.MeetsPasswordPolicy(password));

    [Theory]
    [InlineData("two classes", "sommerfugl1")]
    [InlineData("one class", "sommerfugle")]
    [InlineData("one character short of the floor", "Somme1x")]
    [InlineData("a letter outside ASCII", "SommerfuglÆ1")]
    [InlineData("a symbol the tenant does not list", "Sommer1€x")]
    [InlineData("empty", "")]
    public void Refuses_a_password_the_tenant_would_refuse(string _, string password) =>
        Assert.False(AuthFieldRules.MeetsPasswordPolicy(password));

    [Fact]
    public void Refuses_a_null_password() => Assert.False(AuthFieldRules.MeetsPasswordPolicy(null));

    [Fact]
    public void Accepts_the_ceiling_and_refuses_one_character_over_it()
    {
        var atTheCeiling = "Aa1" + new string('x', AuthFieldRules.PasswordMaximumLength - 3);

        Assert.Equal(AuthFieldRules.PasswordMaximumLength, atTheCeiling.Length);
        Assert.True(AuthFieldRules.MeetsPasswordPolicy(atTheCeiling));
        Assert.False(AuthFieldRules.MeetsPasswordPolicy(atTheCeiling + "x"));
    }

    [Fact]
    public void Accepts_the_floor_exactly()
    {
        var atTheFloor = "Aa1xxxxx";

        Assert.Equal(AuthFieldRules.PasswordMinimumLength, atTheFloor.Length);
        Assert.True(AuthFieldRules.MeetsPasswordPolicy(atTheFloor));
    }

    [Fact]
    public void Accepts_every_symbol_the_tenant_lists()
    {
        Assert.True(AuthFieldRules.MeetsPasswordPolicy("Aa1" + AuthFieldRules.PasswordSymbols));
        Assert.Equal(33, AuthFieldRules.PasswordSymbols.Length);
    }
}
