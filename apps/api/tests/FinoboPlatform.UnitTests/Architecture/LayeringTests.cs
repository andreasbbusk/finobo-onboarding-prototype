using FinoboPlatform.UnitTests.Support;
using Xunit;

namespace FinoboPlatform.UnitTests.Architecture;

/// <summary>
/// The layering rule from the consumer's side, because the build check in
/// <c>Directory.Build.targets</c> runs only while each project's <c>MustNotReference</c> survives.
/// </summary>
public sealed class LayeringTests
{
    private static readonly string[] HostAndPersistence =
        ["Microsoft.AspNetCore", "Microsoft.EntityFrameworkCore", "Npgsql"];

    private static readonly string[] Host = ["Microsoft.AspNetCore"];

    private static readonly string[] SiblingsAndPersistence =
        ["FinoboPlatform.Api", "FinoboPlatform.Infrastructure", "Microsoft.EntityFrameworkCore", "Npgsql"];

    private static readonly string[] ApiAndHost = ["FinoboPlatform.Api", "Microsoft.AspNetCore"];

    private static readonly string[] SystemAssemblies = ["System."];

    [Fact]
    public void Calculator_uses_only_System_assemblies()
    {
        var calculator = typeof(global::FinoboPlatform.Calculator.CalculatorAssembly).Assembly;

        // The positive half shows the prefix matches real references, so the empty half is not vacuous.
        Assert.NotEmpty(AssemblyReferenceAssertions.ReferencesMatching(calculator, SystemAssemblies));
        Assert.Empty(AssemblyReferenceAssertions.ReferencesOutside(calculator, SystemAssemblies));
    }

    [Fact]
    public void Core_references_neither_the_web_host_nor_persistence()
    {
        var offenders = AssemblyReferenceAssertions.ReferencesMatching(
            typeof(Core.CoreAssembly).Assembly,
            HostAndPersistence);

        Assert.Empty(offenders);
    }

    [Fact]
    public void Infrastructure_does_not_reference_the_web_host()
    {
        var offenders = AssemblyReferenceAssertions.ReferencesMatching(
            typeof(Infrastructure.InfrastructureAssembly).Assembly,
            Host);

        Assert.Empty(offenders);
    }

    [Fact]
    public void Email_references_neither_the_api_nor_infrastructure_nor_persistence()
    {
        var offenders = AssemblyReferenceAssertions.ReferencesMatching(
            typeof(global::FinoboPlatform.Email.EmailAssembly).Assembly,
            SiblingsAndPersistence);

        Assert.Empty(offenders);
    }

    [Fact]
    public void HubSpotUpload_references_neither_the_api_nor_the_web_host()
    {
        var offenders = AssemblyReferenceAssertions.ReferencesMatching(
            typeof(global::FinoboPlatform.HubSpotUpload.HubSpotUploadStartup).Assembly,
            ApiAndHost);

        Assert.Empty(offenders);
    }

    [Fact]
    public void Tools_does_not_reference_the_web_host()
    {
        var offenders = AssemblyReferenceAssertions.ReferencesMatching(
            typeof(Tools.ToolsAssembly).Assembly,
            Host);

        Assert.Empty(offenders);
    }

    [Fact]
    public void The_schema_runner_does_not_reference_the_web_host()
    {
        var offenders = AssemblyReferenceAssertions.ReferencesMatching(
            typeof(global::FinoboPlatform.Migrator.MigratorAssembly).Assembly,
            Host);

        Assert.Empty(offenders);
    }
}
