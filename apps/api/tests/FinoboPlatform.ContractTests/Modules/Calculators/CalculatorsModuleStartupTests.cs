using System.Text;
using FinoboPlatform.Api;
using FinoboPlatform.Api.Modules.Calculators;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.Modules.Calculators.Refinancing;
using FinoboPlatform.Core.Modules.Calculators.Refinancing.Interfaces;
using FinoboPlatform.Infrastructure.Calculators;
using FinoboPlatform.Infrastructure.Raadtilbolig.Rates;
using FinoboPlatform.UnitTests.Support.Examples;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Calculators;

/// <summary>
/// What the calculators module registers for the refinancing Director: the configured market and zones, refused
/// at startup when missing or invalid, the switch to Raadtilbolig's rates, and a Director that answers on a host with
/// no database.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class CalculatorsModuleStartupTests
{
    private const string Section = RefinancingMarketOptions.SectionName;

    private const string ZoneSection = RefinancingZoneOptions.SectionName;

    private static readonly Dictionary<string, (Dictionary<string, string?> Settings, string Setting)> InvalidRows =
        new()
        {
            ["a rate listed twice, once as 3.0"] = (
                new()
                {
                    [$"{Section}:BondPrices:0:RatePercent"] = "3",
                    [$"{Section}:BondPrices:0:Price"] = "98",
                    [$"{Section}:BondPrices:1:RatePercent"] = "1",
                    [$"{Section}:BondPrices:1:Price"] = "95",
                    [$"{Section}:BondPrices:2:RatePercent"] = "3.0",
                    [$"{Section}:BondPrices:2:Price"] = "99",
                },
                $"{Section}:BondPrices lists a rate more than once"),
            ["a benchmark rate above 100 %"] = (
                new() { [$"{Section}:BenchmarkRatePercent"] = "100.01" },
                $"{Section}:BenchmarkRatePercent is refused"),
            ["a lending limit of 0"] = (
                new() { [$"{Section}:LendingLimitPercent"] = "0" },
                $"{Section}:LendingLimitPercent is refused"),
            ["a lending limit above 100 %"] = (
                new() { [$"{Section}:LendingLimitPercent"] = "100.01" },
                $"{Section}:LendingLimitPercent is refused"),
            ["a bond price with no price, past a gap in the keys"] = (
                new()
                {
                    [$"{Section}:BondPrices:0:RatePercent"] = "1",
                    [$"{Section}:BondPrices:0:Price"] = "95",
                    [$"{Section}:BondPrices:3:RatePercent"] = "3",
                },
                $"{Section}:BondPrices:3 has no Price."),
            ["a bond price with no rate"] = (
                new() { [$"{Section}:BondPrices:0:Price"] = "98" },
                $"{Section}:BondPrices:0 has no RatePercent."),
            ["a bond price of 0"] = (
                new()
                {
                    [$"{Section}:BondPrices:0:RatePercent"] = "1",
                    [$"{Section}:BondPrices:0:Price"] = "95",
                    [$"{Section}:BondPrices:1:RatePercent"] = "3",
                    [$"{Section}:BondPrices:1:Price"] = "0",
                },
                $"{Section}:BondPrices:1 has a Price of 0."),
            ["a negative bond price"] = (
                BondPrice("3", "-1"),
                $"{Section}:BondPrices:0 has a Price of -1."),
            ["a bond rate of -1"] = (
                BondPrice("-1", "98"),
                $"{Section}:BondPrices:0 has a RatePercent of -1."),
            ["a bond rate of 150"] = (
                BondPrice("150", "98"),
                $"{Section}:BondPrices:0 has a RatePercent of 150."),
            ["a rates timeout of 0"] = (
                new() { [$"{Section}:RaadtilboligRatesTimeout"] = "00:00:00" },
                $"{Section}:RaadtilboligRatesTimeout must be above zero."),
        };

    private static readonly Dictionary<string, (Dictionary<string, string?> Settings, string Setting)> InvalidZoneRows =
        new()
        {
            ["an uplift above 100 %"] = (
                new() { [$"{ZoneSection}:MajorCityUpliftPercent"] = "100.01" },
                $"{ZoneSection}:MajorCityUpliftPercent is refused"),
            ["a negative uplift"] = (
                new() { [$"{ZoneSection}:UnknownUpliftPercent"] = "-1" },
                $"{ZoneSection}:UnknownUpliftPercent is refused"),
            ["a word in the postcode list"] = (
                new() { [$"{ZoneSection}:MajorCityPostcodes"] = "1000-2999, Odense" },
                $"{ZoneSection}:MajorCityPostcodes lists 'Odense', which is neither a postcode nor a range"),
            ["a range with three ends"] = (
                new() { [$"{ZoneSection}:MajorCityPostcodes"] = "1000-2000-2999" },
                $"{ZoneSection}:MajorCityPostcodes lists '1000-2000-2999'"),
            ["a signed postcode"] = (
                new() { [$"{ZoneSection}:MajorCityPostcodes"] = "-1000" },
                $"{ZoneSection}:MajorCityPostcodes lists '-1000'"),
            ["a range ending before it starts"] = (
                new() { [$"{ZoneSection}:MajorCityPostcodes"] = "2999-1000" },
                $"{ZoneSection}:MajorCityPostcodes is refused"),
            ["a postcode below 1000"] = (
                new() { [$"{ZoneSection}:MajorCityPostcodes"] = "999-2999" },
                $"{ZoneSection}:MajorCityPostcodes is refused"),
            ["an empty postcode list"] = (
                new() { [$"{ZoneSection}:MajorCityPostcodes"] = string.Empty },
                $"{ZoneSection}:MajorCityPostcodes is not set."),
            ["a postcode list of commas and blanks"] = (
                new() { [$"{ZoneSection}:MajorCityPostcodes"] = " , ," },
                $"{ZoneSection}:MajorCityPostcodes is not set."),
        };

    // Every required market and zone setting, each valid, so a case that leaves one out shows that one alone stops the start.
    private static readonly Dictionary<string, string?> EverySetting = new()
    {
        [$"{Section}:BenchmarkRatePercent"] = "4",
        [$"{Section}:LendingLimitPercent"] = "80",
        [$"{Section}:UseRaadtilboligRates"] = "false",
        [$"{ZoneSection}:MajorCityUpliftPercent"] = "13",
        [$"{ZoneSection}:UnknownUpliftPercent"] = "8",
        [$"{ZoneSection}:MajorCityPostcodes"] = "1000-2999",
    };

    public static TheoryData<string> InvalidSettings => [.. InvalidRows.Keys];

    public static TheoryData<string> InvalidZoneSettings => [.. InvalidZoneRows.Keys];

    public static TheoryData<string> RequiredSettings => [.. EverySetting.Keys];

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_shipped_settings_give_a_rate_of_4_percent_a_lending_limit_of_80_percent_and_every_bond_at_par()
    {
        var market = await MarketAsync([]);

        Assert.Equal(
            (4m, 80m, MarketSource.Configured),
            (market.BenchmarkRatePercent, market.LendingLimitPercent, market.Source));
        Assert.Empty(market.BondPriceTable.Points);
    }

    [Fact]
    public async Task A_setting_replaces_the_lending_limit() =>
        Assert.Equal(75.5m, (await MarketAsync(new() { [$"{Section}:LendingLimitPercent"] = "75.5" })).LendingLimitPercent);

    [Fact]
    public async Task Binds_the_configured_rate_and_bond_prices_in_their_listed_order()
    {
        var market = await MarketAsync(new()
        {
            [$"{Section}:BenchmarkRatePercent"] = "3.5",
            [$"{Section}:BondPrices:0:RatePercent"] = "3",
            [$"{Section}:BondPrices:0:Price"] = "98",
            [$"{Section}:BondPrices:1:RatePercent"] = "1",
            [$"{Section}:BondPrices:1:Price"] = "95.5",
        });

        Assert.Equal(3.5m, market.BenchmarkRatePercent);
        Assert.Equal([new BondPricePoint(3m, 98m), new BondPricePoint(1m, 95.5m)], market.BondPriceTable.Points);
    }

    [Theory]
    [MemberData(nameof(InvalidSettings))]
    public void An_invalid_market_stops_the_start_and_names_the_setting(string invalid)
    {
        var (settings, setting) = InvalidRows[invalid];

        var refusal = Assert.Throws<InvalidOperationException>(() => Builder(settings).AddCalculatorsModule());

        Assert.StartsWith(setting, refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_shipped_settings_raise_the_major_city_list_13_percent_and_the_unknown_zone_8()
    {
        var zones = await ZonesAsync([]);

        Assert.Equal((13m, 8m), (zones.MajorCityUpliftPercent, zones.UnknownUpliftPercent));
        Assert.Equal(
            [new PostcodeRange(1000, 2999), new(5000, 5270), new(8000, 8270), new(9000, 9220)],
            zones.MajorCityPostcodes);
    }

    // One variable replaces the whole list, so a city can be dropped as well as added.
    [Fact]
    public async Task A_setting_replaces_an_uplift_and_the_whole_major_city_list()
    {
        var zones = await ZonesAsync(new()
        {
            [$"{ZoneSection}:MajorCityUpliftPercent"] = "11.5",
            [$"{ZoneSection}:MajorCityPostcodes"] = " 8000-8270 ,6800,",
        });

        Assert.Equal(11.5m, zones.MajorCityUpliftPercent);
        Assert.Equal([new PostcodeRange(8000, 8270), new PostcodeRange(6800, 6800)], zones.MajorCityPostcodes);
    }

    [Theory]
    [MemberData(nameof(InvalidZoneSettings))]
    public void An_invalid_zone_setting_stops_the_start_and_names_the_setting(string invalid)
    {
        var (settings, setting) = InvalidZoneRows[invalid];

        var refusal = Assert.Throws<InvalidOperationException>(() => Builder(settings).AddCalculatorsModule());

        Assert.StartsWith(setting, refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Every_setting_is_enough_to_start_without_the_shipped_settings()
    {
        Assert.Equal(4m, (await MarketAsync(new(EverySetting), shipped: false)).BenchmarkRatePercent);
        Assert.Equal(13m, (await ZonesAsync(new(EverySetting), shipped: false)).MajorCityUpliftPercent);
    }

    // None of these settings has a default in code, so leaving one out stops the start.
    [Theory]
    [MemberData(nameof(RequiredSettings))]
    public void A_setting_left_unset_stops_the_start_and_names_it(string setting)
    {
        var settings = new Dictionary<string, string?>(EverySetting);
        settings.Remove(setting);

        var refusal = Assert.Throws<InvalidOperationException>(
            () => Builder(settings, shipped: false).AddCalculatorsModule());

        Assert.Equal($"{setting} is not set.", refusal.Message);
    }

    [Fact]
    public void The_application_itself_refuses_to_start_with_a_rate_listed_twice()
    {
        var (settings, setting) = InvalidRows["a rate listed twice, once as 3.0"];

        var refusal = Assert.Throws<InvalidOperationException>(() => PlatformApiHost.Start(settings));

        Assert.StartsWith(setting, refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("false", typeof(ConfiguredMarketAssumptions))]
    [InlineData("true", typeof(RaadtilboligMarketAssumptions))]
    public async Task The_switch_decides_whether_the_market_comes_from_Raadtilbolig(string switchValue, Type source)
    {
        await using var host = HostWithoutRaadtilbolig(switchValue);

        Assert.IsType(source, host.Services.GetRequiredService<IMarketAssumptionsSource>());
    }

    // Example 1's free equity needs the 13 % the shipped settings give its 5000, so matching its figures shows this
    // host's Director calculates with the configured zones, and with the configured rate once the provider fails.
    [Theory]
    [InlineData("false")]
    [InlineData("true")]
    public async Task A_host_with_no_connection_string_calculates_example_1_on_the_configured_rate_either_way(
        string switchValue)
    {
        await using var host = HostWithoutRaadtilbolig(switchValue);

        var outcome = await host.Services.GetRequiredService<IRefinancingDirector>()
            .CalculateAsync(SpecExample.One.Request(), Cancellation);
        var result = Assert.IsType<RefinancingOutcome.Calculated>(outcome).Result;

        Assert.Equal(MarketSource.Configured, result.Market.Source);
        Assert.Equal(SpecExample.One.Figures, RefinancingFigures.Of(result));
    }

    // The secret is blanked so an exported one cannot send the test to the real provider.
    private static PlatformApiHost HostWithoutRaadtilbolig(string switchValue) =>
        PlatformApiHost.Start(new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["ConnectionStrings:Platform"] = string.Empty,
            [$"{Section}:{nameof(RefinancingMarketOptions.UseRaadtilboligRates)}"] = switchValue,
            ["Raadtilbolig:CognitoClientSecret"] = string.Empty,
        });

    private static async Task<MarketAssumptions> MarketAsync(Dictionary<string, string?> settings, bool shipped = true)
    {
        await using var app = Started(settings, shipped);

        return await app.Services.GetRequiredService<IMarketAssumptionsSource>()
            .CurrentAsync(upliftedPropertyValue: 0m, totalDebt: 0m, Cancellation);
    }

    private static async Task<ZoneUplifts> ZonesAsync(Dictionary<string, string?> settings, bool shipped = true)
    {
        await using var app = Started(settings, shipped);

        return app.Services.GetRequiredService<ZoneUplifts>();
    }

    private static WebApplication Started(Dictionary<string, string?> settings, bool shipped)
    {
        var builder = Builder(settings, shipped);
        builder.AddCalculatorsModule();

        return builder.Build();
    }

    private static WebApplicationBuilder Builder(Dictionary<string, string?> settings, bool shipped = true)
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = PlatformEnvironments.Test });

        // Cleared so a local appsettings file or an exported variable cannot decide the case; the tracked
        // appsettings.json comes back unless a case leaves it out, as it carries the market and the zones.
        builder.Configuration.Sources.Clear();

        if (shipped)
        {
            builder.Configuration.AddJsonStream(
                new MemoryStream(Encoding.UTF8.GetBytes(RepositorySources.Read(RepositorySources.ApiSettings))));
        }

        builder.Configuration.AddInMemoryCollection(settings);

        return builder;
    }

    private static Dictionary<string, string?> BondPrice(string ratePercent, string price) =>
        new()
        {
            [$"{Section}:BondPrices:0:RatePercent"] = ratePercent,
            [$"{Section}:BondPrices:0:Price"] = price,
        };
}
