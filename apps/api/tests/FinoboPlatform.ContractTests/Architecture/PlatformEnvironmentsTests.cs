using FinoboPlatform.Api;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace FinoboPlatform.ContractTests.Architecture;

/// <summary>
/// Which environments may pretend an email or an SMS was sent. The allow-list is the whole decision, so
/// it is asserted directly, including the names that must not be on it.
/// </summary>
public sealed class PlatformEnvironmentsTests
{
    [Theory]
    [InlineData("Development")]
    [InlineData(PlatformEnvironments.Test)]
    public void An_unconfigured_provider_may_be_faked_in(string environmentName) =>
        Assert.True(PlatformEnvironments.LogsInsteadOfSending(Named(environmentName)));

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("Preview")]
    public void An_unconfigured_provider_fails_closed_in(string environmentName) =>
        Assert.False(PlatformEnvironments.LogsInsteadOfSending(Named(environmentName)));

    private static StubEnvironment Named(string environmentName) =>
        new StubEnvironment { EnvironmentName = environmentName };

    /// <summary>Just enough <see cref="IHostEnvironment"/> to carry a name.</summary>
    private sealed class StubEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = string.Empty;

        public string ApplicationName { get; set; } = nameof(PlatformEnvironmentsTests);

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } =
            new PhysicalFileProvider(AppContext.BaseDirectory);
    }
}
