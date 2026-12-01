using System.Text.Json;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Infrastructure.Raadtilbolig.Payloads;
using FinoboPlatform.Infrastructure.Raadtilbolig.Rates;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Calculators.Refinancing;

/// <summary>Which of a set's quotes is the cheapest: the lowest interest plus contribution among the usable ones.</summary>
public sealed class CheapestQuoteTests
{
    private const string Usable = """{"institute":"Nordea Kredit","loan_variant":"F5","available":true,"interest_rate":3.5,"contribution_rate":0.5}""";

    // Each row would win against Usable's 4 %, or overflow the sum, were it not passed over.
    private static readonly Dictionary<string, string> UnusableRows = new()
    {
        ["a negative interest rate"] =
            """{"institute":"Totalkredit","loan_variant":"FKort","available":true,"interest_rate":-0.5,"contribution_rate":0.6}""",
        ["an interest rate at decimal's maximum"] =
            """{"institute":"Totalkredit","loan_variant":"F1","available":true,"interest_rate":79228162514264337593543950335,"contribution_rate":0.5}""",
        ["unavailable"] =
            """{"institute":"Totalkredit","loan_variant":"F1","available":false,"interest_rate":1.0,"contribution_rate":0.5,"unavailable_reason":"no price"}""",
        ["a contribution of 0"] =
            """{"institute":"Jyske Realkredit","loan_variant":"FKort","available":true,"interest_rate":2.89,"contribution_rate":0.0}""",
        ["no contribution"] =
            """{"institute":"Jyske Realkredit","loan_variant":"F3","available":true,"interest_rate":2.0,"contribution_rate":null}""",
        ["no interest rate"] =
            """{"institute":"Realkredit Danmark","loan_variant":"F1","available":true,"interest_rate":null,"contribution_rate":0.5}""",
    };

    public static TheoryData<string> Unusable => [.. UnusableRows.Keys];

    [Fact]
    public void Ranks_by_interest_plus_contribution_rather_than_by_interest_alone()
    {
        var cheapest = CheapestQuote.Of(Quotes(
            """{"institute":"Totalkredit","loan_variant":"FKort","available":true,"interest_rate":2.0,"contribution_rate":1.5}""",
            """{"institute":"Realkredit Danmark","loan_variant":"F1","available":true,"interest_rate":2.5,"contribution_rate":0.5}"""));

        Assert.Equal(new QuotedRate(3.0m, new QuotedLoan("Realkredit Danmark", "F1")), cheapest);
    }

    [Theory]
    [MemberData(nameof(Unusable))]
    public void Passes_over_a_cheaper_quote_that_is_unusable(string unusable) =>
        Assert.Equal(
            new QuotedRate(4.0m, new QuotedLoan("Nordea Kredit", "F5")),
            CheapestQuote.Of(Quotes(UnusableRows[unusable], Usable)));

    [Fact]
    public void A_set_whose_rates_lie_above_100_percent_has_no_cheapest() =>
        Assert.Null(CheapestQuote.Of(Quotes(
            """{"institute":"Totalkredit","loan_variant":"F1","available":true,"interest_rate":100.01,"contribution_rate":0.5}""",
            """{"institute":"Nordea Kredit","loan_variant":"F3","available":true,"interest_rate":2.0,"contribution_rate":100.01}""")));

    [Fact]
    public void A_set_with_no_usable_quote_has_no_cheapest() =>
        Assert.Null(CheapestQuote.Of(Quotes([.. UnusableRows.Values])));

    [Fact]
    public void Keeps_an_institute_given_as_an_object_as_its_JSON()
    {
        var cheapest = CheapestQuote.Of(Quotes(
            """{"institute":{"Other":"Ukendt"},"loan_variant":"FKort","available":true,"interest_rate":2.5,"contribution_rate":0.5}"""));

        Assert.Equal("""{"Other":"Ukendt"}""", cheapest?.Loan.Institute);
    }

    private static IReadOnlyList<RateQuote> Quotes(params string[] quotes) =>
        JsonSerializer.Deserialize<RateQuoteResponse>(
            $$"""{"quotes":[{{string.Join(',', quotes)}}]}""",
            JsonSerializerOptions.Web)!.Quotes;
}
