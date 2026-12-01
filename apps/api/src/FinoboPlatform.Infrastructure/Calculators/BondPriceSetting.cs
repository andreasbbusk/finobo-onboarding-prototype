namespace FinoboPlatform.Infrastructure.Calculators;

/// <summary>One configured bond price.</summary>
public sealed class BondPriceSetting
{
    /// <summary>The coupon rate in percent.</summary>
    public decimal? RatePercent { get; set; }

    /// <summary>The price per 100 of principal, so 100 is par.</summary>
    public decimal? Price { get; set; }
}
