namespace FinoboPlatform.Api.Modules.Calculators;

/// <summary>
/// The paths, the tag and the operation ids this module publishes. An operation id names
/// the client's route constant: <c>refinancingCalculator</c> becomes <c>REFINANCING_CALCULATOR_ROUTE</c>.
/// </summary>
internal static class CalculatorsRoutes
{
    /// <summary>The module's route prefix.</summary>
    internal const string Calculators = "/calculators";

    /// <summary>The OpenAPI tag every route here carries.</summary>
    internal const string Tag = "calculators";

    /// <summary>The refinancing calculator for a caller who has an account.</summary>
    internal const string RefinancingCalculator = "/refinancing";

    /// <summary>Operation id for <c>POST /calculators/refinancing</c>.</summary>
    internal const string RefinancingCalculatorOperation = "refinancingCalculator";
}
