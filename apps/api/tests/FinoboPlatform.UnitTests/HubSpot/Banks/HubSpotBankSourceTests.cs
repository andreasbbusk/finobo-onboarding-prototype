using System.Net;
using FinoboPlatform.Core;
using FinoboPlatform.Core.Modules.Onboarding.Banks;
using FinoboPlatform.Infrastructure.HubSpot;
using FinoboPlatform.Infrastructure.HubSpot.Banks;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Hosts;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.UnitTests.HubSpot.Banks;

public sealed class HubSpotBankSourceTests
{
    /// <summary>Three options in HubSpot's shape, one hidden and one whose value is not its label, as on both portals.</summary>
    private const string Property =
        """
        {"name":"beregner_voksen_1_nuvaerende_bank","type":"enumeration","options":[
          {"label":"Danske Bank","value":"Danske Bank","description":"","displayOrder":6,"hidden":false},
          {"label":"SJF Bank","value":"Sparekassen Sjælland-Fyn","description":"","displayOrder":49,"hidden":false},
          {"label":"Sydbank","value":"Sydbank","description":"","displayOrder":78,"hidden":true}]}
        """;

    /// <summary>How long a test waits for what the deadline should end, so a miss fails instead of hanging.</summary>
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(10);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reads_the_property_and_keeps_only_the_visible_options_with_their_values()
    {
        using var host = HubSpotTestHost.With(HubSpotTestHost.Answering(HttpStatusCode.OK, Property));

        var banks = await new HubSpotBankSource(host.Transport).ListAsync(Cancellation);

        Assert.Equal(
            [new BankOption("Danske Bank", "Danske Bank"), new BankOption("SJF Bank", "Sparekassen Sjælland-Fyn")],
            banks);
        Assert.Equal($"/{HubSpotBankSource.PropertyPath}", Assert.Single(host.Calls).Uri.AbsolutePath);
    }

    [Theory]
    [InlineData("""{"options":null}""")]
    [InlineData("""{"options":[{"label":"Danske Bank","value":" ","hidden":false}]}""")]
    [InlineData("""{"options":[{"label":"Danske Bank","hidden":false}]}""")]
    [InlineData("""{"options":[]}""")]
    [InlineData("""{"options":[{"label":"Sydbank","value":"Sydbank","hidden":true}]}""")]
    public async Task Options_that_cannot_replace_the_list_fail_the_read_as_an_invalid_body(string body)
    {
        using var host = HubSpotTestHost.With(HubSpotTestHost.Answering(HttpStatusCode.OK, body));

        var failure = await Assert.ThrowsAsync<HubSpotException>(() => new HubSpotBankSource(host.Transport).ListAsync(Cancellation));

        Assert.Equal(HubSpotFailureKind.InvalidBody, failure.Kind);
    }

    [Fact]
    public async Task A_read_hubspot_never_answers_fails_as_a_timeout_once_its_deadline_passes()
    {
        var clock = new ManualClock(DateTimeOffset.UnixEpoch);
        var callStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);
        using var host = HubSpotTestHost.With(
            HubSpotTestHost.ConfirmingThen(async (_, token) =>
            {
                callStarted.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);

                return RecordingHttpHandler.Response(HttpStatusCode.OK, Property);
            }),
            register: services => services.AddSingleton<TimeProvider>(clock));
        var reading = new HubSpotBankSource(host.Transport).ListAsync(caller.Token);

        try
        {
            await callStarted.Task.WaitAsync(Guard, Cancellation);
            Assert.Contains(Timeouts.HubSpotBankListRead, clock.Armed);
            clock.Advance(Timeouts.HubSpotBankListRead);

            var failure = await Assert.ThrowsAsync<HubSpotException>(() => reading.WaitAsync(Guard, Cancellation));
            Assert.Equal(HubSpotFailureKind.Timeout, failure.Kind);
        }
        finally
        {
            // A read the deadline missed is still in flight, and disposing the host would wait on it.
            await caller.CancelAsync();
            await Task.WhenAny(reading, Task.Delay(Guard, Cancellation));
        }
    }
}
