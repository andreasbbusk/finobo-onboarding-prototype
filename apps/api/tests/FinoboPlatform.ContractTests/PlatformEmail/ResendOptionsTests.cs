using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Email;
using FinoboPlatform.Email;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FinoboPlatform.ContractTests.PlatformEmail;

/// <summary>When the Resend section counts as configured: the key and an address for every kind of mail.</summary>
public sealed class ResendOptionsTests
{
    private const string AccountKey = "Resend:Senders:Account";

    private const string AccountAddress = "Finobo <account@beta.finobo.test>";

    [Fact]
    public void Is_configured_with_the_key_and_an_address_for_every_kind() =>
        Assert.True(EmailTestHost.Configured().IsConfigured);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Is_not_configured_without_the_key(string? apiKey)
    {
        var options = EmailTestHost.Configured();
        options.ApiKey = apiKey;

        Assert.False(options.IsConfigured);
    }

    [Theory]
    [MemberData(nameof(EmailTestHost.Kinds), MemberType = typeof(EmailTestHost))]
    public void Is_not_configured_without_an_address_for(EmailKind kind)
    {
        var options = EmailTestHost.Configured();
        options.Senders.Remove(kind);

        Assert.False(options.IsConfigured);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Is_not_configured_with_a_blank_address(string address)
    {
        var options = EmailTestHost.Configured();
        options.Senders[EmailKind.Account] = address;

        Assert.False(options.IsConfigured);
    }

    // The key api.bicep and entra-mail-router.bicep set as Resend__Senders__Account.
    [Fact]
    public void Binds_the_account_address_from_the_key_the_deployment_sets()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [AccountKey] = AccountAddress })
            .Build();

        var options = ResendOptions.From(configuration);

        Assert.Equal(AccountAddress, options.Senders[EmailKind.Account]);
    }

    [Fact]
    public void Names_the_account_address_by_the_key_the_deployment_sets() =>
        Assert.Equal(AccountKey, ResendOptions.SenderKey(EmailKind.Account));
}
