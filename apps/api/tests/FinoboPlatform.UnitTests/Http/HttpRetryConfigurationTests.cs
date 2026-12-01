using FinoboPlatform.Infrastructure.Http;
using Xunit;

namespace FinoboPlatform.UnitTests.Http;

/// <summary>When shared HTTP retry settings are accepted or rejected.</summary>
public sealed class HttpRetryConfigurationTests
{
    [Fact]
    public void Accepts_one_retry() =>
        HttpRetryConfiguration.RequireRetryCountPollyAccepts(1, "Provider.MaxRetryAttempts");

    [Fact]
    public void Rejects_zero_retries_at_registration()
    {
        var failure = Assert.Throws<InvalidOperationException>(() =>
            HttpRetryConfiguration.RequireRetryCountPollyAccepts(0, "Provider.MaxRetryAttempts"));

        Assert.Equal(
            "Provider.MaxRetryAttempts is 0; Polly accepts 1 or more. "
            + "Retries cannot be switched off through this option.",
            failure.Message);
    }
}
