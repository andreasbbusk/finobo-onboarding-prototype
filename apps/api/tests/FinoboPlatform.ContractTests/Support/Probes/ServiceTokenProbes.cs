using FinoboPlatform.ContractTests.Support.Hosts;
namespace FinoboPlatform.ContractTests.Support.Probes;

/// <summary>The routes <see cref="ServiceTokenProbeHost"/> publishes, one per arrangement the guard is held to.</summary>
internal static class ServiceTokenProbes
{
    /// <summary>Guarded by an active <c>hubspot_sync</c> token.</summary>
    internal const string HubspotSyncProbe = "/__probe/service-token/hubspot-sync";

    /// <summary>
    /// Guarded and binding an annotated required body — the arrangement the
    /// 401-before-400 ordering is about.
    /// </summary>
    internal const string BodyProbe = "/__probe/service-token/body";

    /// <summary>
    /// Declares the guard and no purpose — the misconfiguration reached by writing
    /// the metadata by hand instead of calling <c>.RequireServiceToken(purpose)</c>.
    /// </summary>
    internal const string NoPurposeProbe = "/__probe/service-token/no-purpose";
}
