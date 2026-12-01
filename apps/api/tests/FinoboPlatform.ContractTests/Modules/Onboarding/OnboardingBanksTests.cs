using System.Net;
using System.Text.Json.Nodes;
using FinoboPlatform.Api.Modules.Onboarding;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Modules.Onboarding;
using FinoboPlatform.Core.Modules.Onboarding.Banks;
using FinoboPlatform.Infrastructure.HubSpot;
using FinoboPlatform.Infrastructure.HubSpot.Banks;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Onboarding;

/// <summary><c>GET /onboarding/banks</c> at the wire: served from the stored list, refreshed first when it is stale.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class OnboardingBanksTests
{
    private const string BanksPath = "/onboarding/banks";

    private const string NoVisibleBank = """{"options":[{"label":"Sydbank","value":"Sydbank","hidden":true}]}""";

    private static readonly string[] StoredNames = ["Østjydsk Bank", "Ærø Sparekasse", "SEB Kort Bank", "Saxo Bank", "Arbejdernes Landsbank"];

    private static readonly BankOption[] Stored = [.. StoredNames.Select(name => new BankOption(name, name))];

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_fresh_list_is_served_in_Danish_order_without_asking_HubSpot()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.Banks.Stored = new StoredBanks(Stored, DateTimeOffset.MaxValue);

        var (status, names) = await ListAsync(host);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(["Arbejdernes Landsbank", "Saxo Bank", "SEB Kort Bank", "Ærø Sparekasse", "Østjydsk Bank"], names);
        Assert.Null(await OtherNameAsync(host));
        Assert.Equal(0, host.BankSource.Calls);
    }

    // Matched on the HubSpot value, so a renamed label is still served as another bank.
    [Theory]
    [InlineData("Anden bank")]
    [InlineData("Andet pengeinstitut")]
    public async Task Another_bank_is_served_apart_from_the_real_banks(string label)
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.Banks.Stored = new StoredBanks([new BankOption(label, "Anden bank"), .. Stored], DateTimeOffset.MaxValue);

        var (status, names) = await ListAsync(host);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(["Arbejdernes Landsbank", "Saxo Bank", "SEB Kort Bank", "Ærø Sparekasse", "Østjydsk Bank"], names);
        Assert.Equal(label, await OtherNameAsync(host));
    }

    [Fact]
    public async Task A_list_stored_before_the_latest_refresh_time_is_refreshed_first()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.Banks.Stored = new StoredBanks(Stored, Stale());
        host.BankSource.Offered = [new BankOption("SJF Bank", "Sparekassen Sjælland-Fyn"), new BankOption("Danske Bank", "Danske Bank")];

        var (status, names) = await ListAsync(host);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(["Danske Bank", "SJF Bank"], names);
        Assert.Equal(1, host.Banks.Replaces);
    }

    [Fact]
    public async Task A_failed_refresh_serves_the_stored_list_and_raises_an_issue()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.Banks.Stored = new StoredBanks(Stored, Stale());
        host.BankSource.Failure = new HubSpotException("properties.get", HubSpotFailureKind.Http, status: 403);

        var (status, names) = await ListAsync(host);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(StoredNames.Length, names.Count);
        Assert.Equal(0, host.Banks.Replaces);
        var issue = Assert.Single(host.Issues.Captured);
        Assert.Equal((IssueLevel.Error, BankListRefresh.FailedIssue), (issue.Level, issue.Message));
        Assert.Equal(
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["reason"] = nameof(HubSpotException),
                ["kind"] = nameof(HubSpotFailureKind.Http),
                ["status"] = 403,
            },
            issue.Context);
    }

    [Fact]
    public async Task HubSpot_offering_no_visible_bank_keeps_the_stored_list_and_raises_an_issue()
    {
        using var http = new HttpClient(new ScriptedHubSpotSocket(HttpStatusCode.OK, NoVisibleBank))
        {
            BaseAddress = new Uri("https://api.hubapi.com/"),
        };
        await using var host = await OnboardingApiHost.StartAsync(
            bankSource: new HubSpotBankSource(new HubSpotTransport(http, TimeProvider.System)));
        host.Banks.Stored = new StoredBanks(Stored, Stale());

        var (status, names) = await ListAsync(host);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(StoredNames.Length, names.Count);
        Assert.Equal(0, host.Banks.Replaces);
        var issue = Assert.Single(host.Issues.Captured);
        Assert.Equal(nameof(HubSpotFailureKind.InvalidBody), issue.Context?["kind"]);
    }

    [Fact]
    public async Task An_empty_list_whose_refresh_fails_answers_503()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.Banks.Stored = new StoredBanks([], null);
        host.BankSource.Failure = new HubSpotException("properties.get", HubSpotFailureKind.Timeout);

        using var response = await host.Client.SendAsync(OnboardingApiHost.Anonymous(HttpMethod.Get, BanksPath), Cancellation);
        var envelope = await ErrorEnvelopeView.ReadAsync(response);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(("service_unavailable", OnboardingMessages.BanksUnavailable), (envelope.Code, envelope.Message));
        Assert.Single(host.Issues.Captured);
    }

    private static DateTimeOffset Stale() => BankRefreshSchedule.LatestDueAt(DateTimeOffset.UtcNow).AddMinutes(-1);

    private static async Task<string?> OtherNameAsync(OnboardingApiHost host)
    {
        using var response = await host.Client.SendAsync(OnboardingApiHost.Anonymous(HttpMethod.Get, BanksPath), Cancellation);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(Cancellation));

        return body?["other"]?["name"]?.GetValue<string>();
    }

    private static async Task<(HttpStatusCode Status, List<string?> Names)> ListAsync(OnboardingApiHost host)
    {
        using var response = await host.Client.SendAsync(OnboardingApiHost.Anonymous(HttpMethod.Get, BanksPath), Cancellation);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(Cancellation));
        var names = body?["banks"]?.AsArray().Select(bank => bank?["name"]?.GetValue<string>()).ToList() ?? [];

        return (response.StatusCode, names);
    }
}
