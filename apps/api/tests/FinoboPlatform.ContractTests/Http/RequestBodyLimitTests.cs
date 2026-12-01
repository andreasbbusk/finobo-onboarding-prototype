using System.Net;
using System.Text;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using Xunit;
using static FinoboPlatform.Api.Http.RequestBodyLimit.PlatformRequestBodyLimitStartup;

namespace FinoboPlatform.ContractTests.Http;

/// <summary>
/// The request-body limit, against <c>Program.cs</c> on Kestrel, because <c>TestServer</c> enforces
/// no body limit. The route is anonymous, so its body is bound without a credential.
/// </summary>
[Collection(PlatformHostSuite.Name)]
public sealed class RequestBodyLimitTests
{
    private const string SendOtpPath = "/otp/send";

    private const string BodyStart = """{"phone":"+4520202020" """;

    // An unknown key as the last bytes, so its 400 shows the whole body was read.
    private const string BodyEnd = ""","bogus":1}""";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_body_over_the_limit_is_refused_with_the_envelope(bool chunked)
    {
        await using var host = PlatformApiHost.Start(overKestrel: true);
        using var request = Post(MaxRequestBodyBytes + 1, chunked);

        using var response = await host.Client.SendAsync(request, Cancellation);

        // The status first: without the envelope the body is empty and reading it fails to parse.
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);

        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(("bad_request", BodyTooLargeMessage, null), (envelope.Code, envelope.Message, envelope.Details));
    }

    [Fact]
    public async Task A_body_at_the_limit_is_read_to_its_last_byte()
    {
        await using var host = PlatformApiHost.Start(overKestrel: true);
        using var request = Post(MaxRequestBodyBytes, chunked: false);

        using var response = await host.Client.SendAsync(request, Cancellation);
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("""{"$.bogus":["Invalid"]}""", envelope.Details.ToString());
    }

    /// <summary>A JSON body of exactly <paramref name="byteCount"/> bytes, padded with whitespace.</summary>
    private static HttpRequestMessage Post(long byteCount, bool chunked)
    {
        var padding = new string(' ', (int)byteCount - BodyStart.Length - BodyEnd.Length);
        var request = new HttpRequestMessage(HttpMethod.Post, SendOtpPath)
        {
            Content = new StringContent(BodyStart + padding + BodyEnd, Encoding.UTF8, "application/json"),
        };

        request.Headers.TransferEncodingChunked = chunked;
        return request;
    }
}
