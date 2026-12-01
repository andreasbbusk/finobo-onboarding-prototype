using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Email;
using Xunit;

namespace FinoboPlatform.ContractTests.EntraMailRouter.OtpSend;

/// <summary>The mail a callout sends, as Resend receives it: from and to whom, in what words, under which idempotency key.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class OtpMailTests
{
    private const string AnotherCode = "62951413";

    private static readonly Guid OurTenant = SyntheticAuthenticationEvents.Tenant.TenantId;

    [Fact]
    public async Task Mails_the_code_in_the_danish_template_to_the_callouts_address()
    {
        await using var host = await EntraMailRouterHost.StartAsync();

        Assert.Equal(HttpStatusCode.OK, await host.PostAcceptedCalloutAsync(OtpSendCalloutSamples.Body(OurTenant)));

        using var sent = JsonDocument.Parse(Assert.Single(host.Resend.Calls).Body!);
        Assert.Equal(
            OtpSendCalloutSamples.Address,
            Assert.Single(sent.RootElement.GetProperty("to").EnumerateArray()).GetString());
        Assert.Equal("Din kode til Finobo", sent.RootElement.GetProperty("subject").GetString());
        Assert.Contains(
            $"<strong>{OtpSendCalloutSamples.Code}</strong>",
            sent.RootElement.GetProperty("html").GetString(),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Mails_the_code_from_the_account_address()
    {
        await using var host = await EntraMailRouterHost.StartAsync();

        await host.PostAcceptedCalloutAsync(OtpSendCalloutSamples.Body(OurTenant));

        using var sent = JsonDocument.Parse(Assert.Single(host.Resend.Calls).Body!);
        Assert.Equal(
            EmailTestHost.SenderAddress(EmailKind.Account),
            sent.RootElement.GetProperty("from").GetString());
    }

    [Fact]
    public async Task Keys_the_send_on_the_correlation_id_and_a_digest_of_the_code()
    {
        await using var host = await EntraMailRouterHost.StartAsync();

        await host.PostAcceptedCalloutAsync(OtpSendCalloutSamples.Body(OurTenant));

        var key = Assert.Single(host.Resend.Calls).IdempotencyKey;
        Assert.Equal($"entra-otp/{OtpSendCalloutSamples.CorrelationId}/{Digest(OtpSendCalloutSamples.Code)}", key);
        Assert.DoesNotContain(OtpSendCalloutSamples.Code, key, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Presents_the_same_key_for_the_same_callout_twice()
    {
        await using var host = await EntraMailRouterHost.StartAsync();

        await host.PostAcceptedCalloutAsync(OtpSendCalloutSamples.Body(OurTenant));
        await host.PostAcceptedCalloutAsync(OtpSendCalloutSamples.Body(OurTenant));

        Assert.Equal(2, host.Resend.Calls.Count);
        Assert.Equal(host.Resend.Calls[0].IdempotencyKey, host.Resend.Calls[1].IdempotencyKey);
    }

    [Fact]
    public async Task Presents_a_new_key_for_a_new_code_in_the_same_flow()
    {
        await using var host = await EntraMailRouterHost.StartAsync();

        await host.PostAcceptedCalloutAsync(OtpSendCalloutSamples.Body(OurTenant));
        await host.PostAcceptedCalloutAsync(OtpSendCalloutSamples.Body(OurTenant, code: AnotherCode));

        Assert.Equal(2, host.Resend.Calls.Count);
        Assert.NotEqual(host.Resend.Calls[0].IdempotencyKey, host.Resend.Calls[1].IdempotencyKey);
    }

    private static string Digest(string code) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(code)));
}
