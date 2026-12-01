using FinoboPlatform.Infrastructure.Raadtilbolig.Mapping;
using FinoboPlatform.Infrastructure.Raadtilbolig.Payloads;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Address;

/// <summary>
/// The three-rung value ladder and its half-krone rounding: ties go up, where .NET's default
/// overload would round them to even.
/// </summary>
public sealed class EstimatedValueTests
{
    [Fact]
    public void The_model_estimate_beats_a_sale_and_a_valuation()
    {
        var property = Housing() with
        {
            PredictedTotalPurchaseSum = 4_000_000,
            CurrentPurchasePrice = 3_000_000,
            CurrentTransferType = "normal_free_market",
            LatestPropertyValuation = 2_500_000,
        };

        Assert.Equal(new EstimatedValueResult(4_000_000, ValueSignal.Avm), EstimatedValue.Of(property));
    }

    [Fact]
    public void The_last_free_market_sale_is_next_when_there_is_no_model_estimate()
    {
        var property = Housing() with
        {
            CurrentPurchasePrice = 3_100_000,
            CurrentTransferType = "normal_free_market",
            LatestPropertyValuation = 2_500_000,
        };

        Assert.Equal(new EstimatedValueResult(3_100_000, ValueSignal.LastSale), EstimatedValue.Of(property));
    }

    [Fact]
    public void A_transfer_that_is_not_a_free_market_sale_is_skipped()
    {
        var property = Housing() with
        {
            CurrentPurchasePrice = 2_000_000,
            CurrentTransferType = "gift",
            LatestPropertyValuation = 4_800_000,
        };

        Assert.False(EstimatedValue.IsFreeMarketTransfer("gift"));
        Assert.Equal(new EstimatedValueResult(4_800_000, ValueSignal.Vur), EstimatedValue.Of(property));
    }

    [Fact]
    public void A_live_Danish_free_market_label_counts_as_a_sale()
    {
        var property = Housing() with
        {
            CurrentPurchasePrice = 2_750_000,
            CurrentTransferType = "Almindelig fri handel",
            LatestPropertyValuation = 2_400_000,
        };

        Assert.True(EstimatedValue.IsFreeMarketTransfer("Almindelig fri handel"));
        Assert.Equal(new EstimatedValueResult(2_750_000, ValueSignal.LastSale), EstimatedValue.Of(property));
    }

    [Fact]
    public void A_zero_model_estimate_falls_through_to_the_last_free_market_sale()
    {
        var property = Housing() with
        {
            PredictedTotalPurchaseSum = 0,
            CurrentPurchasePrice = 3_100_000,
            CurrentTransferType = "normal_free_market",
            LatestPropertyValuation = 2_500_000,
        };

        Assert.Equal(new EstimatedValueResult(3_100_000, ValueSignal.LastSale), EstimatedValue.Of(property));
    }

    [Fact]
    public void A_zero_model_estimate_without_a_sale_falls_through_to_the_public_valuation()
    {
        var property = Housing() with
        {
            PredictedTotalPurchaseSum = 0,
            LatestPropertyValuation = 2_500_000,
        };

        Assert.Equal(new EstimatedValueResult(2_500_000, ValueSignal.Vur), EstimatedValue.Of(property));
    }

    [Fact]
    public void A_zero_sale_falls_through_to_the_public_valuation()
    {
        var property = Housing() with
        {
            CurrentPurchasePrice = 0,
            CurrentTransferType = "normal_free_market",
            LatestPropertyValuation = 2_500_000,
        };

        Assert.Equal(new EstimatedValueResult(2_500_000, ValueSignal.Vur), EstimatedValue.Of(property));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.4)]
    [InlineData(-1_000)]
    public void Every_rung_rounding_to_zero_or_less_is_no_value(double amount)
    {
        var property = Housing() with
        {
            PredictedTotalPurchaseSum = (decimal)amount,
            CurrentPurchasePrice = (decimal)amount,
            CurrentTransferType = "normal_free_market",
            LatestPropertyValuation = (decimal)amount,
        };

        Assert.Equal(new EstimatedValueResult(null, null), EstimatedValue.Of(property));
    }

    [Fact]
    public void No_signal_at_all_is_no_value() =>
        Assert.Equal(new EstimatedValueResult(null, null), EstimatedValue.Of(Housing()));

    [Theory]
    [InlineData(2_500_000.5, 2_500_001)]
    [InlineData(2_500_001.5, 2_500_002)]
    [InlineData(2_500_000.4, 2_500_000)]
    public void A_half_krone_rounds_the_way_JavaScript_rounds_it(double predicted, double expected) =>
        Assert.Equal(
            (decimal)expected,
            EstimatedValue.Of(Housing() with { PredictedTotalPurchaseSum = (decimal)predicted }).Value);

    private static HousingPropertyV3 Housing() => new()
    {
        Address = "Test",
        AddressSlug = "test-1-2100-kobenhavn",
        PropertyId = 1,
    };
}
