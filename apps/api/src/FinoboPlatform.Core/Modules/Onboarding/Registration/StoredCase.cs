using FinoboPlatform.Core.Modules.Calculators;

namespace FinoboPlatform.Core.Modules.Onboarding.Registration;

/// <summary>A pre-account case just stored, and the run stored on it.</summary>
/// <param name="Id">The anonymous person the case is on; a bearer key to the case, so never logged.</param>
public sealed record StoredCase(Guid Id, RefinancingCalculatorRun Run);
