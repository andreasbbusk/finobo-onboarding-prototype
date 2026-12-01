using Microsoft.Extensions.DependencyInjection;

namespace FinoboPlatform.ContractTests.Support.Probes;

/// <summary>
/// The assembly's one <c>AddValidation()</c> call site: the generator names its resolver after
/// itself, so a second call fails the build with <c>CS8785</c>.
/// </summary>
internal static class ProbeValidation
{
    /// <summary>Registers validation for every probe shape in the assembly.</summary>
    internal static void AddProbeValidation(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddValidation();
    }
}
