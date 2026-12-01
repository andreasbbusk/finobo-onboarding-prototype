using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Core.Modules.Calculators.Refinancing.Interfaces;

namespace FinoboPlatform.Infrastructure.Calculators;

/// <summary>The market as configured under <c>Calculators:Refinancing</c>, the same for every calculation.</summary>
public sealed class ConfiguredMarketAssumptions : IMarketAssumptionsSource
{
    private const string Section = RefinancingMarketOptions.SectionName;

    private readonly Task<MarketAssumptions> _assumptions;

    /// <summary>The configured market, checked once so that an invalid setting stops the host from starting.</summary>
    /// <exception cref="InvalidOperationException">
    /// The benchmark rate or the lending limit is not set or out of range, a bond price lacks its rate or price or has one out of
    /// range, or a rate is listed twice.
    /// </exception>
    public ConfiguredMarketAssumptions(RefinancingMarketOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _assumptions = Task.FromResult(Assumptions(options));
    }

    /// <inheritdoc/>
    public Task<MarketAssumptions> CurrentAsync(
        decimal upliftedPropertyValue,
        decimal totalDebt,
        CancellationToken cancellationToken) => _assumptions;

    private static MarketAssumptions Assumptions(RefinancingMarketOptions options)
    {
        var bondPrices = BondPrices(options.BondPrices);

        try
        {
            return new MarketAssumptions(
                RequiredSetting.Of(options.BenchmarkRatePercent, Section, nameof(RefinancingMarketOptions.BenchmarkRatePercent)),
                RequiredSetting.Of(options.LendingLimitPercent, Section, nameof(RefinancingMarketOptions.LendingLimitPercent)),
                bondPrices,
                MarketSource.Configured);
        }
        catch (ArgumentOutOfRangeException refusal)
        {
            // The engine names the refused setting after its parameter, which is also the setting's name.
            throw Refused($"{refusal.ParamName} is refused", refusal);
        }
    }

    private static BondPriceTable BondPrices(IDictionary<string, BondPriceSetting> settings)
    {
        var points = settings.Select(Point).ToList();

        try
        {
            return new BondPriceTable(points);
        }
        catch (ArgumentException refusal) when (refusal is not ArgumentOutOfRangeException)
        {
            throw Refused($"{nameof(RefinancingMarketOptions.BondPrices)} lists a rate more than once", refusal);
        }
    }

    // The engine owns the ranges, so it is asked about the rate beside a par price first; then only the price can fail.
    private static BondPricePoint Point(KeyValuePair<string, BondPriceSetting> entry)
    {
        var setting = $"{nameof(RefinancingMarketOptions.BondPrices)}:{entry.Key}";
        var rate = entry.Value.RatePercent ?? throw Refused($"{setting} has no {nameof(BondPriceSetting.RatePercent)}");
        var price = entry.Value.Price ?? throw Refused($"{setting} has no {nameof(BondPriceSetting.Price)}");
        var point = new BondPricePoint(rate, price);
        var atPar = new BondPricePoint(rate, BondPriceTable.Par);

        Accepted(atPar, setting, nameof(BondPriceSetting.RatePercent), rate);
        Accepted(point, setting, nameof(BondPriceSetting.Price), price);

        return point;
    }

    private static void Accepted(BondPricePoint point, string setting, string field, decimal value)
    {
        try
        {
            _ = new BondPriceTable([point]);
        }
        catch (ArgumentOutOfRangeException refusal)
        {
            throw Refused(FormattableString.Invariant($"{setting} has a {field} of {value}"), refusal);
        }
    }

    private static InvalidOperationException Refused(string problem) => SettingRefusal.Of(Section, problem);

    private static InvalidOperationException Refused(string problem, ArgumentException refusal) =>
        SettingRefusal.Of(Section, problem, refusal);
}
