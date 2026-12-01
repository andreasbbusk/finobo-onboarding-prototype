using FinoboPlatform.Core.Auth.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace FinoboPlatform.IntegrationTests.Auth;

/// <summary>
/// Resolves the person directory out of a scope's service provider, so a test names the port
/// rather than the container call that reaches it.
/// </summary>
internal static class PersonDirectoryScopes
{
    /// <summary>The person directory bound to the given scope.</summary>
    internal static IPersonDirectory Directory(this IServiceProvider services) =>
        services.GetRequiredService<IPersonDirectory>();
}
