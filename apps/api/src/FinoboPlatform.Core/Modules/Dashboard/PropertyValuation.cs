namespace FinoboPlatform.Core.Modules.Dashboard;

/// <summary>One entry in the <c>platform.property_value</c> append log.</summary>
/// <param name="Id">The append-log row's stable tie-break.</param>
/// <param name="RecordedAt">When the valuation was written, in UTC.</param>
/// <param name="Value">The valuation in kroner, carried as <c>numeric</c> stores it.</param>
/// <param name="Source">Where the value came from: one of the four <c>property_value_source_check</c> values.</param>
public sealed record PropertyValuation(Guid Id, DateTime RecordedAt, decimal Value, string Source);
