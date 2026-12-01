namespace FinoboPlatform.Core.Modules.Calculators;

/// <summary>
/// What the calculator module's failures reach the client and the operator with. Public because
/// the person lookup raises its failure in <c>Infrastructure</c>, the only layer that reads a SQLSTATE.
/// </summary>
public static class CalculatorMessages
{
    /// <summary>500 from the person lookup that precedes a run for a signed-in caller.</summary>
    public const string PersonResolveFailed = "Failed to resolve person for calculator run";

    /// <summary>The Sentry Issue raised when a refused persist was answered 200 anyway.</summary>
    public const string PersistFailed = "Calculator: persist failed; returning unpersisted result";
}
