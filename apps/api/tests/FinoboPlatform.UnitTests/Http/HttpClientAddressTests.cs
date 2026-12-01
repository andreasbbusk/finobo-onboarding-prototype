using FinoboPlatform.Infrastructure.Http;
using Xunit;

namespace FinoboPlatform.UnitTests.Http;

/// <summary>How shared HTTP client base addresses are slash-normalized.</summary>
public sealed class HttpClientAddressTests
{
    [Fact]
    public void Appends_a_missing_trailing_slash() =>
        Assert.Equal(
            new Uri("https://provider.example/api/"),
            HttpClientAddress.WithTrailingSlash(new Uri("https://provider.example/api")));

    [Fact]
    public void Preserves_an_existing_trailing_slash()
    {
        var address = new Uri("https://provider.example/api/");

        Assert.Same(address, HttpClientAddress.WithTrailingSlash(address));
    }
}
