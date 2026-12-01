using FinoboPlatform.EntraMailRouter;
using Xunit;

namespace FinoboPlatform.ContractTests.Architecture;

/// <summary>
/// The router's reference rule from the consumer's side, because the build check in
/// <c>Directory.Build.targets</c> runs only while its <c>MustNotReference</c> survives.
/// </summary>
public sealed class EntraMailRouterHostTests
{
    [Fact]
    public void The_worker_does_not_reference_the_platform_api()
    {
        var references = typeof(EntraMailRouterStartup).Assembly
            .GetReferencedAssemblies()
            .Select(reference => reference.Name)
            .ToList();

        Assert.Contains("Microsoft.Identity.Web", references);
        Assert.DoesNotContain("FinoboPlatform.Api", references);
    }
}
