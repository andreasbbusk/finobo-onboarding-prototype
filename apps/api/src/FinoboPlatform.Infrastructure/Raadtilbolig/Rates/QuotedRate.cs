using FinoboPlatform.Calculator.Refinancing.Inputs;

namespace FinoboPlatform.Infrastructure.Raadtilbolig.Rates;

/// <summary>A quote's yearly rate in percent, interest plus contribution, and the loan it was quoted for.</summary>
internal sealed record QuotedRate(decimal RatePercent, QuotedLoan Loan);
