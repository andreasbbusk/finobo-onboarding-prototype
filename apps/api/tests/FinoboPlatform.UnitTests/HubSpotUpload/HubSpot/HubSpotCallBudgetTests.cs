using System.Diagnostics;
using System.Net;
using FinoboPlatform.HubSpotUpload.HubSpot;
using FinoboPlatform.HubSpotUpload.ServiceBus;
using FinoboPlatform.HubSpotUpload.Writes;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Hosts;
using Xunit;

namespace FinoboPlatform.UnitTests.HubSpotUpload.HubSpot;

// A budget first refills a second after it is built and each stopwatch starts before that, so a slow
// machine only lengthens a wait; the slack covers timer resolution.
public sealed class HubSpotCallBudgetTests
{
    private static readonly TimeSpan Waited = TimeSpan.FromMilliseconds(750);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public void Four_searches_in_one_second_do_not_wait()
    {
        using var budget = new HubSpotCallBudget();

        for (var search = 0; search < HubSpotCallBudget.SearchesPerSecond; search++)
        {
            Assert.True(budget.SearchAsync(Cancellation).IsCompletedSuccessfully);
        }
    }

    [Fact]
    public async Task A_fifth_search_in_one_second_waits_for_the_refill()
    {
        var elapsed = Stopwatch.StartNew();
        using var host = HubSpotTestHost.Uploading(
            HubSpotTestHost.Answering(HttpStatusCode.OK, """{"total":0,"results":[]}"""),
            new RecordingLogger<ServiceBusSettlement>());
        var queued = ContactWriteMessage.From(new ContactWrite("anna@example.dk", new Dictionary<string, string>()));

        for (var search = 0; search <= HubSpotCallBudget.SearchesPerSecond; search++)
        {
            await host.Settlement.SettleAsync(RecordingSessionMessageArgs.For(queued, Cancellation));
        }

        Assert.True(elapsed.Elapsed >= Waited, $"Five searches took {elapsed.Elapsed}.");
    }

    [Fact]
    public async Task A_sixteenth_call_in_one_second_waits_for_the_refill()
    {
        var elapsed = Stopwatch.StartNew();
        using var budget = new HubSpotCallBudget();

        for (var call = 0; call <= HubSpotCallBudget.CallsPerSecond; call++)
        {
            await budget.CallAsync(Cancellation);
        }

        Assert.True(elapsed.Elapsed >= Waited, $"Sixteen calls took {elapsed.Elapsed}.");
    }
}
