namespace FinoboPlatform.Core.Modules.Calculators.Refinancing;

/// <summary>A default put in place of a loan's missing or unknown field, recorded for the audit.</summary>
/// <param name="LoanPosition">The loan's zero-based position in the request.</param>
public sealed record AppliedDefault(int LoanPosition, LoanField Field, DefaultCause Cause);
