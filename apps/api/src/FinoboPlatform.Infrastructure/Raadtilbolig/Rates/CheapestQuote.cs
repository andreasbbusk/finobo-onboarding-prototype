using System.Text.Json;
using FinoboPlatform.Calculator.Arithmetic;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Infrastructure.Raadtilbolig.Payloads;

namespace FinoboPlatform.Infrastructure.Raadtilbolig.Rates;

/// <summary>The cheapest of a set's quotes: the lowest interest plus contribution among the usable ones.</summary>
internal static class CheapestQuote
{
    /// <summary>The cheapest usable quote's rate and loan.</summary>
    /// <returns>Null when no quote in the set is usable.</returns>
    internal static QuotedRate? Of(IEnumerable<RateQuote> quotes) =>
        quotes.Select(Usable).OfType<QuotedRate>().MinBy(quoted => quoted.RatePercent);

    // Interest plus contribution, as both are charged on the debt and the configured rate is all-in. A contribution
    // of 0 reads as missing data, and a rate outside 0 to 100 % would win the set or overflow the sum.
    private static QuotedRate? Usable(RateQuote quote) =>
        quote is
        {
            Available: true,
            InterestRatePercent: { } interest and >= 0m and <= Percent.Whole,
            ContributionRatePercent: { } contribution and > 0m and <= Percent.Whole,
        }
            ? new QuotedRate(
                interest + contribution,
                new QuotedLoan(Label(quote.Institute), Label(quote.LoanVariant)))
            : null;

    // Either field is a name or a one-key object such as {"Other": "Ukendt"}, which is kept as its JSON.
    private static string Label(JsonElement value) =>
        value.ValueKind == JsonValueKind.String && value.GetString() is { } name ? name : value.GetRawText();
}
