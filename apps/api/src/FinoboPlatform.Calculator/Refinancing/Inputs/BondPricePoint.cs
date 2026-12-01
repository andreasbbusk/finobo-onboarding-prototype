namespace FinoboPlatform.Calculator.Refinancing.Inputs;

/// <summary>The price of a bond with one coupon rate.</summary>
/// <param name="RatePercent">The coupon rate in percent.</param>
/// <param name="Price">The price per 100 of principal, so 100 is par.</param>
public readonly record struct BondPricePoint(decimal RatePercent, decimal Price);
