using System.Net;
using System.Text.Json.Nodes;
using FinoboPlatform.Api.Modules.Onboarding;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Onboarding;
using FinoboPlatform.Core.Modules.Onboarding.Banks;
using FinoboPlatform.HubSpotUpload.Writes;
using Microsoft.Extensions.Logging;
using Xunit;
using static FinoboPlatform.ContractTests.Support.RefinancingCalculatorBodies;

namespace FinoboPlatform.ContractTests.Modules.Onboarding;

public sealed partial class OnboardingCalculationTests
{
    [Fact]
    public async Task A_bank_is_queued_and_stored_as_its_HubSpot_value()
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(host, Proved(WithBank("\"SJF Bank\"")));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Sparekassen Sjælland-Fyn", QueuedProperties(host)[ContactPropertyNames.CurrentBank]);
        Assert.Equal("Sparekassen Sjælland-Fyn", host.Households.RequestedEconomy?.CurrentBank);
        Assert.Empty(DroppedBankLines(host));
    }

    // An unreadable list would log a drop if the list were read without a bank.
    [Fact]
    public async Task Without_a_bank_none_is_queued_and_the_bank_list_is_not_read()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.Banks.ReadFailure = new InternalErrorException(OnboardingMessages.BanksReadFailed);

        using var response = await SendAsync(host, Proved(WithBank("null")));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain(ContactPropertyNames.CurrentBank, QueuedProperties(host).Keys);
        Assert.Empty(DroppedBankLines(host));
    }

    [Theory]
    [InlineData("\"Sparekassen Sjælland-Fyn\"")]
    [InlineData("\"sjf bank\"")]
    [InlineData("\" SJF Bank\"")]
    [InlineData("\"\"")]
    [InlineData("\"Sydbank\"")]
    public async Task A_bank_the_stored_list_does_not_name_is_dropped_and_the_rest_calculated_queued_and_stored(string bank)
    {
        await using var host = await OnboardingApiHost.StartAsync();

        using var response = await SendAsync(host, Proved(WithBank(bank)));

        AssertBankDropped(host, response, "not_listed");
        Assert.Empty(host.Issues.Captured);
    }

    // The empty table is stale, so a refresh would find the bank the source offers.
    [Fact]
    public async Task An_empty_stored_list_drops_the_bank_without_asking_HubSpot()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.Banks.Stored = new StoredBanks([], null);
        host.BankSource.Offered = [new BankOption("SJF Bank", "Sparekassen Sjælland-Fyn")];

        using var response = await SendAsync(host, Proved(WithBank("\"SJF Bank\"")));

        AssertBankDropped(host, response, "not_listed");
        Assert.Equal((0, 0), (host.BankSource.Calls, host.Banks.Replaces));
        Assert.Empty(host.Issues.Captured);
    }

    [Fact]
    public async Task A_bank_list_that_cannot_be_read_drops_the_bank_and_raises_an_issue_without_it()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.Banks.ReadFailure = new InternalErrorException(OnboardingMessages.BanksReadFailed);

        using var response = await SendAsync(host, Proved(WithBank("\"SJF Bank\"")));

        AssertBankDropped(host, response, "list_unreadable");
        var issue = Assert.Single(host.Issues.Captured);
        Assert.Equal((IssueLevel.Error, OnboardingEndpoints.BankListUnreadableIssue), (issue.Level, issue.Message));
        Assert.Equal(
            new Dictionary<string, object?>(StringComparer.Ordinal) { ["reason"] = "list_unreadable" },
            issue.Context);
    }

    [Fact]
    public async Task A_bank_list_read_cancelled_with_the_request_raises_no_issue()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.Banks.ReadFailure = new OperationCanceledException();

        using var response = await SendAsync(host, Proved(WithBank("\"SJF Bank\"")));

        Assert.Empty(host.Issues.Captured);
        Assert.Empty(DroppedBankLines(host));
        Assert.Empty(host.HubSpotUpload.Calculations);
    }

    [Fact]
    public async Task A_calculation_that_fails_raises_no_bank_issue()
    {
        await using var host = await OnboardingApiHost.StartAsync();
        host.Market.Failure = new InvalidOperationException("market unavailable");
        host.Banks.ReadFailure = new InternalErrorException(OnboardingMessages.BanksReadFailed);

        using var response = await SendAsync(host, Proved(WithBank("\"SJF Bank\"")));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Empty(host.Issues.Captured);
    }

    /// <summary>Calculated, queued and stored without the bank, and the drop logged once without it.</summary>
    private static void AssertBankDropped(OnboardingApiHost host, HttpResponseMessage response, string reason)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain(ContactPropertyNames.CurrentBank, QueuedProperties(host).Keys);
        Assert.NotNull(host.Households.RequestedSize);
        Assert.Null(host.Households.RequestedEconomy?.CurrentBank);
        var line = Assert.Single(DroppedBankLines(host));
        Assert.Equal(LogLevel.Warning, line.Level);
        Assert.Equal(["Reason", "{OriginalFormat}"], line.Fields.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(reason, line.Fields["Reason"]);
    }

    private static IEnumerable<CapturedLog> DroppedBankLines(OnboardingApiHost host) =>
        host.Logs.Records.Where(log =>
            log.Category == typeof(OnboardingEndpoints).FullName
            && (log.Message.StartsWith("Calculation goes on without the bank", StringComparison.Ordinal)
                || log.Message.StartsWith("Request goes on without a bank", StringComparison.Ordinal)));

    /// <summary>The request carrying <paramref name="bank"/>, raw JSON.</summary>
    private static string WithBank(string bank)
    {
        var body = JsonNode.Parse(RequestBody())!;
        body["bank"] = JsonNode.Parse(bank);

        return body.ToJsonString();
    }
}
