using FinoboPlatform.Core.Auth.PlusAddresses;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinoboPlatform.Api.Auth;

/// <summary>Registers the plus-address policy in the mode the host's environment calls for.</summary>
internal static class PlatformPlusAddressPolicyStartup
{
    // Every module that refuses plus addresses calls this, so TryAdd keeps one registration whatever the order.
    /// <summary>Registers the one policy, in the mode <see cref="ModeFor"/> picks.</summary>
    internal static void AddPlatformPlusAddressPolicy(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.TryAddSingleton(new PlusAddressPolicy(ModeFor(builder.Environment)));
    }

    // Local development and every preview share one tenant, and sign-up tests there use name+pr…@finobo.dk.
    /// <summary>The policy's mode for <paramref name="environment"/>.</summary>
    /// <returns><see cref="PlusAddressMode.RefuseAll"/> in Production, <see cref="PlusAddressMode.FinoboDomainOnly"/> anywhere else.</returns>
    internal static PlusAddressMode ModeFor(IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);

        return environment.IsProduction() ? PlusAddressMode.RefuseAll : PlusAddressMode.FinoboDomainOnly;
    }
}
