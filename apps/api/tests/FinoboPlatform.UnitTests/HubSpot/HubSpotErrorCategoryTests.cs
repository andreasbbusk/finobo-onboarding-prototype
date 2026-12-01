using System.Net;
using FinoboPlatform.Infrastructure.HubSpot;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;

namespace FinoboPlatform.UnitTests.HubSpot;

/// <summary>How much of an error body is read for its category.</summary>
public sealed class HubSpotErrorCategoryTests
{
    /// <summary>Bounds a read that should stop at the cap, so a read without one fails instead of running forever.</summary>
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(5);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_endless_error_body_is_read_no_further_than_the_cap()
    {
        var body = new EndlessBody();
        using var response = new HttpResponseMessage(HttpStatusCode.BadGateway) { Content = new StreamContent(body) };

        var category = await HubSpotErrorCategory.ReadAsync(response, Cancellation).WaitAsync(Guard, Cancellation);

        Assert.Null(category);
        Assert.Equal(HubSpotBoundedBody.MaxBytes + 1, body.BytesRead);
    }

    [Fact]
    public async Task A_body_exactly_at_the_cap_is_still_read()
    {
        const string Prefix = "{\"category\":\"BAD_GATEWAY\",\"message\":\"";
        const string Suffix = "\"}";
        var padding = new string('x', HubSpotBoundedBody.MaxBytes - Prefix.Length - Suffix.Length);
        using var response = new HttpResponseMessage(HttpStatusCode.BadGateway)
        {
            Content = new StringContent(Prefix + padding + Suffix),
        };

        Assert.Equal("BAD_GATEWAY", await HubSpotErrorCategory.ReadAsync(response, Cancellation));
    }
}
