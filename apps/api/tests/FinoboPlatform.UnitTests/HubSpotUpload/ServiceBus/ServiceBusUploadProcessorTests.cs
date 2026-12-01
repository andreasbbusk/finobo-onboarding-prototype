using System.Net;
using Azure.Identity;
using Azure.Messaging.ServiceBus;
using FinoboPlatform.HubSpotUpload.ServiceBus;
using FinoboPlatform.Infrastructure.ServiceBus;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Hosts;
using Xunit;

namespace FinoboPlatform.UnitTests.HubSpotUpload.ServiceBus;

public sealed class ServiceBusUploadProcessorTests
{
    private const string Namespace = "sbns-test-platform-finobo.servicebus.windows.net";

    private readonly RecordingIssueReporter _issues = new();

    public static TheoryData<Exception, ServiceBusErrorSource, bool> Errors => new()
    {
        { new UnauthorizedAccessException("Listen claim required"), ServiceBusErrorSource.AcceptSession, true },
        { new AuthenticationFailedException("no identity"), ServiceBusErrorSource.Receive, true },
        { new ServiceBusException("gone", ServiceBusFailureReason.MessagingEntityNotFound), ServiceBusErrorSource.AcceptSession, true },
        { new ServiceBusException("off", ServiceBusFailureReason.MessagingEntityDisabled), ServiceBusErrorSource.Receive, true },
        { new InvalidOperationException("a bug in the handler"), ServiceBusErrorSource.ProcessMessageCallback, true },
        { new ServiceBusException("blip", ServiceBusFailureReason.ServiceCommunicationProblem), ServiceBusErrorSource.Receive, false },
        { new ServiceBusException("lost", ServiceBusFailureReason.SessionLockLost), ServiceBusErrorSource.ProcessMessageCallback, false },
    };

    [Theory]
    [MemberData(nameof(Errors))]
    public async Task Only_an_error_a_person_must_clear_raises_an_issue_and_it_carries_the_reason_alone(
        Exception failure,
        ServiceBusErrorSource source,
        bool raised)
    {
        await using var host = HubSpotTestHost.Uploading(
            HubSpotTestHost.Answering(HttpStatusCode.OK, "{}"),
            new RecordingLogger<ServiceBusSettlement>(),
            TimeProvider.System,
            _issues);

        await host.Processor.ReportErrorAsync(new ProcessErrorEventArgs(failure, source, Namespace, "sbq-hubspot-upload", CancellationToken.None));

        Assert.Equal(raised ? 1 : 0, _issues.Captured.Count);
        Assert.All(_issues.Captured, issue =>
        {
            Assert.Equal((true, ServiceBusUploadProcessor.FailedIssue), (issue.IsError, issue.Message));
            Assert.Equal(FailureReason.Of(failure), issue.Context!["reason"]);
        });
    }

    [Fact]
    public void The_session_lock_is_renewed_past_every_backoff_a_write_can_wait_out()
    {
        var options = ServiceBusUploadProcessor.Options(HubSpotTestHost.MaxDeliveryCount);

        Assert.True(options.MaxAutoLockRenewalDuration > TimeSpan.FromMinutes(31));
    }
}
