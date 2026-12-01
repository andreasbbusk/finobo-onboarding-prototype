namespace FinoboPlatform.Core.Modules.Calculators;

// A whitelist, and the GDPR control: Postgres puts row values in `detail`, which on
// calculator_result_refinancing are a customer's figures. The scrubber's `detail` mask is only a backstop.

/// <summary>A refused calculator persist, reduced to what may leave the database layer.</summary>
/// <param name="ErrorCode">The SQLSTATE, where the failure reached the server at all.</param>
/// <param name="Message">The server's message, or the transport's where no statement was sent.</param>
/// <param name="Hint">The server's hint.</param>
public sealed record CalculatorRunFailure(string? ErrorCode, string Message, string? Hint);
