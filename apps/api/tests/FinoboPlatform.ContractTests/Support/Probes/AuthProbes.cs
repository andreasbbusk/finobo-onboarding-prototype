using FinoboPlatform.ContractTests.Support.Hosts;

namespace FinoboPlatform.ContractTests.Support.Probes;

/// <summary>The routes <see cref="AuthProbeHost"/> publishes, owned by the suite.</summary>
internal static class AuthProbes
{
    /// <summary>Guarded by the pre-account phone-verified proof cookie.</summary>
    internal const string ProofProbe = "/__probe/auth/proof";
}
