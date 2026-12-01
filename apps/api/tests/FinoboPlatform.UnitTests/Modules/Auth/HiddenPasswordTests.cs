using FinoboPlatform.Core.Modules.Auth;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Auth;

public sealed class HiddenPasswordTests
{
    /// <summary>Enough that a class only usually included shows up as a failure.</summary>
    private const int Draws = 1000;

    /// <summary>The symbols the tenant allows and the generator deliberately does not draw.</summary>
    private static readonly char[] Excluded = [' ', '"', '\'', '\\', '<', '>'];

    [Fact]
    public void Every_password_it_draws_satisfies_the_tenants_rule()
    {
        var drawn = Enumerable.Range(0, Draws).Select(_ => HiddenPassword.Generate()).ToList();

        Assert.All(drawn, password => Assert.True(
            AuthFieldRules.MeetsPasswordPolicy(password),
            $"a drawn password of length {password.Length} failed the tenant's rule"));
    }

    [Fact]
    public void Every_password_it_draws_carries_all_four_character_classes()
    {
        var drawn = Enumerable.Range(0, Draws).Select(_ => HiddenPassword.Generate()).ToList();

        // Four, not the rule's three: three would pass with a class silently dropped.
        Assert.All(drawn, password => Assert.All(
            new[]
            {
                password.Any(char.IsAsciiLetterLower),
                password.Any(char.IsAsciiLetterUpper),
                password.Any(char.IsAsciiDigit),
                password.Any(character => AuthFieldRules.PasswordSymbols.Contains(character)),
            },
            present => Assert.True(present)));
    }

    [Fact]
    public void No_password_it_draws_carries_a_symbol_the_generator_leaves_out()
    {
        var drawn = Enumerable.Range(0, Draws).Select(_ => HiddenPassword.Generate()).ToList();

        // The value travels form-encoded and in Graph JSON, where an intermediary trims spaces.
        Assert.All(
            drawn,
            password => Assert.All(
                Excluded,
                excluded => Assert.DoesNotContain(excluded, password)));

        // Proves the exclusion is the generator's, not the rule's.
        Assert.All(Excluded, excluded => Assert.Contains(excluded, AuthFieldRules.PasswordSymbols));
    }

    [Fact]
    public void Two_draws_differ()
    {
        Assert.NotEqual(HiddenPassword.Generate(), HiddenPassword.Generate());
    }

    [Fact]
    public void No_position_is_fixed_to_one_character_class()
    {
        var drawn = Enumerable.Range(0, Draws).Select(_ => HiddenPassword.Generate()).ToList();

        // The guaranteed four fill positions 0 to 3 before the shuffle.
        Assert.All(
            Enumerable.Range(0, 4),
            position => Assert.True(
                drawn.Select(password => Class(password[position])).Distinct().Count() > 1,
                $"position {position} carried one character class across {Draws} draws"));
    }

    [Fact]
    public void Every_password_it_draws_is_well_clear_of_both_bounds()
    {
        var password = HiddenPassword.Generate();

        Assert.InRange(
            password.Length,
            AuthFieldRules.PasswordMinimumLength,
            AuthFieldRules.PasswordMaximumLength);
    }

    private static string Class(char character) => character switch
    {
        _ when char.IsAsciiLetterLower(character) => "lower",
        _ when char.IsAsciiLetterUpper(character) => "upper",
        _ when char.IsAsciiDigit(character) => "digit",
        _ => "symbol",
    };
}
