namespace FinoboPlatform.Core.Modules.Calculators.Refinancing.Interfaces;

/// <summary>The one entry point for a refinancing calculation, whichever route the request came by.</summary>
public interface IRefinancingDirector
{
    /// <summary>Maps the request, fetches the market and runs the engine, or says why it cannot.</summary>
    /// <exception cref="ArgumentNullException">The request, its loan list or one of its loans is null.</exception>
    Task<RefinancingOutcome> CalculateAsync(RefinancingRequest request, CancellationToken cancellationToken);
}
