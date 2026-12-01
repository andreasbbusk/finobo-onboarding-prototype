using System.Net;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.EntraMailRouter.OtpSend;
using Xunit;

namespace FinoboPlatform.ContractTests.EntraMailRouter.OtpSend;

/// <summary>Five codes per address in fifteen minutes, delivered or in flight, however the address is cased or padded.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class RecipientSendCapTests
{
    private const string AnotherAddress = "someone.else@example.com";

    private const int Cap = 5;

    // More than the cap, so failed sends that counted would fill it.
    private const int FailedSends = 7;

    private static readonly Guid OurTenant = SyntheticAuthenticationEvents.Tenant.TenantId;

    [Fact]
    public async Task Mails_five_codes_to_one_address_and_answers_the_sixth_503()
    {
        await using var host = await EntraMailRouterHost.StartAsync();

        await FillTheCapAsync(host, OtpSendCalloutSamples.Address);
        var sixth = await host.PostAcceptedCalloutAsync(Body(OtpSendCalloutSamples.Address));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, sixth);
        Assert.Equal(Cap, host.Resend.Calls.Count);
    }

    [Fact]
    public async Task Counts_no_failed_send_against_the_cap()
    {
        await using var host = await EntraMailRouterHost.StartAsync(resend: ScriptedResendHandler.AcceptingAfter(FailedSends));

        for (var send = 0; send < FailedSends; send++)
        {
            Assert.Equal(HttpStatusCode.BadGateway, await host.PostAcceptedCalloutAsync(Body(OtpSendCalloutSamples.Address)));
        }

        await FillTheCapAsync(host, OtpSendCalloutSamples.Address);
        var sixth = await host.PostAcceptedCalloutAsync(Body(OtpSendCalloutSamples.Address));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, sixth);
        Assert.Equal(FailedSends + Cap, host.Resend.Calls.Count);
    }

    [Fact]
    public async Task Counts_sends_still_in_flight_against_the_cap()
    {
        var resend = ScriptedResendHandler.HoldingFirst(Cap);
        await using var host = await EntraMailRouterHost.StartAsync(resend: resend);

        var inFlight = PostConcurrently(host, Cap);
        await resend.WaitForHeldSendsAsync();
        var sixth = await host.PostAcceptedCalloutAsync(Body(OtpSendCalloutSamples.Address));
        var callsWhileHeld = resend.Calls.Count;
        resend.AcceptHeldSends();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, sixth);
        Assert.Equal(Cap, callsWhileHeld);
        Assert.All(await Task.WhenAll(inFlight), status => Assert.Equal(HttpStatusCode.OK, status));
    }

    [Fact]
    public async Task Frees_the_place_of_an_in_flight_send_that_fails()
    {
        var resend = ScriptedResendHandler.HoldingFirst(Cap);
        await using var host = await EntraMailRouterHost.StartAsync(resend: resend);

        var inFlight = PostConcurrently(host, Cap);
        await resend.WaitForHeldSendsAsync();
        resend.RefuseHeld(0, HttpStatusCode.InternalServerError);
        var failed = await await Task.WhenAny(inFlight);
        var later = await host.PostAcceptedCalloutAsync(Body(OtpSendCalloutSamples.Address));
        resend.AcceptHeldSends();
        await Task.WhenAll(inFlight);

        Assert.Equal(HttpStatusCode.BadGateway, failed);
        Assert.Equal(HttpStatusCode.OK, later);
        Assert.Equal(Cap + 1, resend.Calls.Count);
    }

    [Fact]
    public void Frees_one_place_however_often_a_reservation_is_disposed()
    {
        using var cap = new RecipientSendCap();
        using var released = Assert.IsType<SendReservation>(cap.TryReserve(OtpSendCalloutSamples.Address));
        var held = Enumerable.Range(1, Cap - 1).Select(_ => cap.TryReserve(OtpSendCalloutSamples.Address)).ToList();

        released.Dispose();
        released.Dispose();

        Assert.All(held, Assert.NotNull);
        Assert.NotNull(cap.TryReserve(OtpSendCalloutSamples.Address));
        Assert.Null(cap.TryReserve(OtpSendCalloutSamples.Address));
    }

    [Fact]
    public void Refuses_to_commit_a_released_reservation()
    {
        using var cap = new RecipientSendCap();
        var reservation = Assert.IsType<SendReservation>(cap.TryReserve(OtpSendCalloutSamples.Address));

        reservation.Dispose();

        Assert.Throws<InvalidOperationException>(reservation.Commit);
    }

    [Theory]
    [InlineData("CALLOUT.RECIPIENT@EXAMPLE.COM")]
    [InlineData("  callout.recipient@example.com ")]
    [InlineData("Callout.Recipient@Example.com\t")]
    public async Task Counts_an_address_that_differs_only_in_case_or_padding_against_the_same_cap(string variant)
    {
        await using var host = await EntraMailRouterHost.StartAsync();

        await FillTheCapAsync(host, variant);
        var sixth = await host.PostAcceptedCalloutAsync(Body(OtpSendCalloutSamples.Address));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, sixth);
    }

    [Fact]
    public async Task Leaves_another_address_its_own_cap()
    {
        await using var host = await EntraMailRouterHost.StartAsync();

        await FillTheCapAsync(host, OtpSendCalloutSamples.Address);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, await host.PostAcceptedCalloutAsync(Body(OtpSendCalloutSamples.Address)));
        Assert.Equal(HttpStatusCode.OK, await host.PostAcceptedCalloutAsync(Body(AnotherAddress)));
    }

    private static async Task FillTheCapAsync(EntraMailRouterHost host, string address)
    {
        for (var send = 0; send < Cap; send++)
        {
            Assert.Equal(HttpStatusCode.OK, await host.PostAcceptedCalloutAsync(Body(address)));
        }
    }

    private static Task<HttpStatusCode>[] PostConcurrently(EntraMailRouterHost host, int callouts) =>
        [.. Enumerable.Range(0, callouts).Select(_ => host.PostAcceptedCalloutAsync(Body(OtpSendCalloutSamples.Address)))];

    private static string Body(string address) => OtpSendCalloutSamples.Body(OurTenant, address: address);
}
