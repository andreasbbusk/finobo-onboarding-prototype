using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Calculator.Refinancing.Profiles;
using FinoboPlatform.Core.Modules.Calculators.Refinancing.Interfaces;
using FinoboPlatform.Infrastructure.Calculators;
using FinoboPlatform.Infrastructure.Raadtilbolig.Payloads;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.Raadtilbolig.Rates;

/// <summary>The market from Raadtilbolig's cheapest quote for the property, or the configured market when it fails.</summary>
/// <param name="timeout">How long the quote may take before the configured market applies.</param>
internal sealed partial class RaadtilboligMarketAssumptions(
    RaadtilboligTransport transport,
    ConfiguredMarketAssumptions configured,
    TimeSpan timeout,
    ILogger<RaadtilboligMarketAssumptions> logger) : IMarketAssumptionsSource
{
    // The benchmark's variable variants.
    private static readonly string[] VariableVariants = ["FKort", "F1", "F3", "F5"];

    /// <inheritdoc/>
    public async Task<MarketAssumptions> CurrentAsync(
        decimal upliftedPropertyValue,
        decimal totalDebt,
        CancellationToken cancellationToken)
    {
        var fallback = await configured.CurrentAsync(upliftedPropertyValue, totalDebt, cancellationToken);

        // No plan's new loan is above the lending limit, and the provider appears to charge no contribution above it,
        // so the quote stops there too.
        var principal = decimal.Min(totalDebt, fallback.LendingLimitOn(upliftedPropertyValue));

        // No principal has no rate to quote, so the configured rate applies without asking or warning.
        if (principal <= 0m)
        {
            return fallback;
        }

        // One budget for the lookup, so a slow provider delays the calculation by at most this much.
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(timeout);

        try
        {
            return await QuotedAsync(upliftedPropertyValue, principal, fallback, budget.Token);
        }
        catch (RaadtilboligException refused)
        {
            return Fallback(fallback, RatesFallbackReason.Refused(refused.Failure.Kind), refused.Failure.Status);
        }
        // The transport passes a cancelled token's exception on as is, so here it is the budget, not the caller.
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Fallback(fallback, RatesFallbackReason.Timeout);
        }
    }

    private async Task<MarketAssumptions> QuotedAsync(
        decimal upliftedPropertyValue,
        decimal principal,
        MarketAssumptions fallback,
        CancellationToken cancellationToken)
    {
        var answer = await transport.PostAsync<RateQuoteRequest, RateQuoteResponse>(
            RaadtilboligOptions.RatesPath,
            VariableRequest(upliftedPropertyValue, principal),
            cancellationToken);

        return CheapestQuote.Of(answer.Quotes) is { } benchmark
            ? Live(benchmark, fallback)
            : Fallback(fallback, RatesFallbackReason.NoUsableVariableQuote);
    }

    // The provider prices no bonds and sets no lending limit, so the configured ones stay. The engine owns the
    // rate range.
    private MarketAssumptions Live(QuotedRate benchmark, MarketAssumptions fallback)
    {
        try
        {
            return new MarketAssumptions(
                benchmark.RatePercent,
                fallback.LendingLimitPercent,
                fallback.BondPriceTable,
                MarketSource.Raadtilbolig,
                benchmark.Loan);
        }
        catch (ArgumentOutOfRangeException)
        {
            return Fallback(fallback, RatesFallbackReason.RateOutOfRange);
        }
    }

    internal static RateQuoteRequest VariableRequest(decimal propertyValue, decimal principal) =>
        new()
        {
            Principal = principal,
            Property = new RateQuoteProperty { Value = propertyValue },
            LoanVariants = VariableVariants,
            InterestOnlyYears = InterestOnlyBenchmarkProfile.InterestOnlyYears,
        };

    private MarketAssumptions Fallback(MarketAssumptions fallback, string reason, int? status = null)
    {
        LogFallback(reason, status);

        return fallback;
    }

    // Reason and status only: a rate, an amount or the property's value would describe the customer's home.
    [LoggerMessage(
        EventId = 28,
        Level = LogLevel.Warning,
        Message = "Raadtilbolig rates unavailable, so the configured rate applies {Reason} {Status}")]
    private partial void LogFallback(string reason, int? status);
}
