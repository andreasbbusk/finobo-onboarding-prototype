namespace FinoboPlatform.Core.Modules.Calculators;

/// <summary>The keys a calculator run is stored under.</summary>
public static class CalculatorKeys
{
    /// <summary>A signed-in caller's run over the case they sent.</summary>
    public const string Refinancing = "refinancing";

    // The recall reads only this key, so a later calculator run cannot replace onboarding's result.
    /// <summary>The run onboarding stores and <c>GET /onboarding/result</c> serves.</summary>
    public const string Onboarding = "onboarding";
}
