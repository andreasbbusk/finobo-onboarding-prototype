using System.Net;
using System.Text;
using FinoboPlatform.Core.Modules.Address.Provider;
using FinoboPlatform.Infrastructure.Raadtilbolig;
using FinoboPlatform.Infrastructure.Raadtilbolig.Payloads;
using FinoboPlatform.Infrastructure.Raadtilbolig.Rates;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Hosts;
using Xunit;
using static FinoboPlatform.UnitTests.Support.Hosts.RaadtilboligTestHost;

namespace FinoboPlatform.UnitTests.Modules.Address;

/// <summary>The transport's POST, through the real registration with a handler at the socket: what it sends and refuses.</summary>
public sealed class RaadtilboligTransportTests
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_post_states_its_body_length_rather_than_going_out_chunked()
    {
        using var host = RaadtilboligTestHost.With(
            IssuingThen(HttpStatusCode.OK, RecordedRateQuotes.Response()));

        await PostAsync(host);
        var call = Assert.Single(host.ApiCalls);

        Assert.Equal(Encoding.UTF8.GetByteCount(call.Body!), call.ContentLength);
    }

    [Fact]
    public async Task A_post_answer_with_a_null_where_its_payload_promises_a_value_is_a_shape_failure_naming_it()
    {
        using var host = RaadtilboligTestHost.With(IssuingThen(HttpStatusCode.OK, """{"quotes":null}"""));

        var refused = await Assert.ThrowsAsync<RaadtilboligException>(() => PostAsync(host));

        Assert.Equal(AddressProviderFailureKind.UnexpectedShape, refused.Failure.Kind);
        Assert.Equal(["quotes:invalid_type"], refused.Failure.Issues);
    }

    private static Task<RateQuoteResponse> PostAsync(RaadtilboligTestHost host) =>
        host.Transport.PostAsync<RateQuoteRequest, RateQuoteResponse>(
            RaadtilboligOptions.RatesPath,
            RaadtilboligMarketAssumptions.VariableRequest(4_000_000m, 2_450_000m),
            Cancellation);
}
