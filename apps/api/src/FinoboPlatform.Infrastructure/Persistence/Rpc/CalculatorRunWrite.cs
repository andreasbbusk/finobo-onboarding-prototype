namespace FinoboPlatform.Infrastructure.Persistence.Rpc;

// One type: adjacent jsonb strings are transposable at a call site, and swapping two writes an audit
// row that reads plausibly and is wrong.

/// <summary>The audit and run-level payload of one calculator run.</summary>
/// <param name="InputJson">The engine's input. The function rejects NULL.</param>
/// <param name="OutputJson">The engine's result. The function rejects NULL.</param>
/// <param name="RefinancingJson">The run's figures and rules version. The function rejects anything but an object.</param>
public sealed record CalculatorRunWrite(
    string InputJson,
    string OutputJson,
    string RefinancingJson);
