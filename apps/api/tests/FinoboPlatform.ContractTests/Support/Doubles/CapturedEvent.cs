namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <param name="DistinctId">Who the event was attributed to.</param>
/// <param name="Name">Which event.</param>
/// <param name="Properties">What travelled with it.</param>
internal sealed record CapturedEvent(
    string DistinctId,
    string Name,
    IReadOnlyDictionary<string, object>? Properties);
