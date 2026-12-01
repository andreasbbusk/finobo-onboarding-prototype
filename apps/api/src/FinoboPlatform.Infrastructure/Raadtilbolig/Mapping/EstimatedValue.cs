using System.Collections.Frozen;
using FinoboPlatform.Calculator.Arithmetic;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Infrastructure.Raadtilbolig.Payloads;

namespace FinoboPlatform.Infrastructure.Raadtilbolig.Mapping;

/// <summary>The value ladder: the model estimate, then the last free-market sale, then the public valuation.</summary>
internal static class EstimatedValue
{
    /// <summary>Stamped into the provenance blob, so a stored value can be re-derived or spotted as stale.</summary>
    internal const string FormulaVersion = "rtb-v1";

    // Both vocabularies: the provider's free-form field carries snake_case in the fixtures and Danish
    // labels live, and dropping either demotes real sales to the public valuation.
    private static readonly FrozenSet<string> FreeMarketTransfers = new[]
    {
        "normal_free_market",
        "partial_normal_free_market",
        "share_transfer",
        "almindelig fri handel",
        "delvis almindelig fri handel",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether a transfer label means a sale at market price — a gift or a family
    /// transfer changes hands at a price that says nothing about worth.
    /// </summary>
    internal static bool IsFreeMarketTransfer(string? transferType) =>
        transferType is not null && FreeMarketTransfers.Contains(transferType.Trim());

    /// <summary>The best value signal the payload carries.</summary>
    internal static EstimatedValueResult Of(HousingPropertyV3 property)
    {
        if (PositiveWholeAmount(property.PredictedTotalPurchaseSum) is { } predicted)
        {
            return new EstimatedValueResult(predicted, ValueSignal.Avm);
        }

        if (PositiveWholeAmount(property.CurrentPurchasePrice) is { } paid
            && IsFreeMarketTransfer(property.CurrentTransferType))
        {
            return new EstimatedValueResult(paid, ValueSignal.LastSale);
        }

        return PositiveWholeAmount(property.LatestPropertyValuation) is { } valued
            ? new EstimatedValueResult(valued, ValueSignal.Vur)
            : new EstimatedValueResult(Value: null, Signal: null);
    }

    // The provider sends 0 where it has no figure, as for a plot, and the calculator refuses a 0 value.
    // Checked after rounding, because the rounded amount is the one published.
    private static decimal? PositiveWholeAmount(decimal? amount) =>
        amount is { } raw && Rounding.Nearest(raw) is > 0m and var rounded ? rounded : null;

    /// <summary>The wire spelling of a signal, as the provenance blob carries it; null where there is none.</summary>
    internal static string? WireValue(ValueSignal? signal) => signal switch
    {
        null => null,
        ValueSignal.Avm => PropertyValueSignals.Avm,
        ValueSignal.LastSale => PropertyValueSignals.LastSale,
        ValueSignal.Vur => "vur",
        _ => throw new ArgumentOutOfRangeException(nameof(signal)),
    };

    /// <summary>The spelling <c>estimatedValueSignal</c> publishes for a signal; null where there is none.</summary>
    internal static string? PublishedValue(ValueSignal? signal) => signal switch
    {
        null => null,
        ValueSignal.Avm => PropertyValueSignals.Avm,
        ValueSignal.LastSale => PropertyValueSignals.LastSale,
        ValueSignal.Vur => PropertyValueSignals.PublicValuation,
        _ => throw new ArgumentOutOfRangeException(nameof(signal)),
    };
}
