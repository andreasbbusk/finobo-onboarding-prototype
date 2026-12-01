using System.Net;
using Azure.Messaging.ServiceBus;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.Infrastructure.Meetings;
using FinoboPlatform.Infrastructure.ServiceBus;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Hosts;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.UnitTests.Meetings;

/// <summary>Which of the invitation processor's errors raise an issue.</summary>
public sealed class MeetingInvitationProcessorTests : IAsyncDisposable
{
    private const string NamespaceName = "sbns-test-platform-finobo.servicebus.windows.net";

    private const string QueueName = "sbq-meeting-invitations";

    private readonly RecordingIssueReporter _issues = new();

    private readonly ServiceProvider _scopes;

    // Never started: only the error handler is driven.
    private readonly ServiceBusClient _serviceBus = new(NamespaceName, new ScriptedCredential("token"));

    public MeetingInvitationProcessorTests() =>
        _scopes = new ServiceCollection().AddScoped<IIssueReporter>(_ => _issues).BuildServiceProvider();

    public static TheoryData<Exception, ServiceBusErrorSource, bool> Errors => new()
    {
        { new UnauthorizedAccessException("Listen claim required"), ServiceBusErrorSource.Receive, true },
        { new ServiceBusException("gone", ServiceBusFailureReason.MessagingEntityNotFound), ServiceBusErrorSource.Receive, true },
        { new ServiceBusException("receive disabled", ServiceBusFailureReason.MessagingEntityDisabled), ServiceBusErrorSource.Receive, true },
        { new InvalidOperationException("a bug in the handler"), ServiceBusErrorSource.ProcessMessageCallback, true },
        { new ServiceBusException("blip", ServiceBusFailureReason.ServiceCommunicationProblem), ServiceBusErrorSource.Receive, false },
        { new ServiceBusException("lost", ServiceBusFailureReason.MessageLockLost), ServiceBusErrorSource.ProcessMessageCallback, false },
    };

    public async ValueTask DisposeAsync()
    {
        await _serviceBus.DisposeAsync();
        await _scopes.DisposeAsync();
    }

    [Theory]
    [MemberData(nameof(Errors))]
    public async Task Only_an_error_a_person_must_clear_raises_an_issue_and_it_carries_the_reason_alone(
        Exception failure,
        ServiceBusErrorSource source,
        bool raised)
    {
        using var graph = DirectoryStub.Answering(HttpStatusCode.OK);
        var scopes = _scopes.GetRequiredService<IServiceScopeFactory>();
        var processor = new MeetingInvitationProcessor(
            _serviceBus.CreateProcessor(QueueName),
            new MeetingInvitationSettlement(graph.Graph, 6, scopes, TimeProvider.System, new RecordingLogger<MeetingInvitationSettlement>()),
            scopes,
            new RecordingLogger<MeetingInvitationProcessor>());

        await processor.ReportErrorAsync(new ProcessErrorEventArgs(failure, source, NamespaceName, QueueName, CancellationToken.None));

        Assert.Equal(raised ? 1 : 0, _issues.Captured.Count);
        Assert.All(_issues.Captured, issue =>
        {
            Assert.Equal(MeetingInvitationProcessor.FailedIssue, issue.Message);
            Assert.Equal(new Dictionary<string, object?> { ["source"] = source.ToString(), ["reason"] = FailureReason.Of(failure) }, issue.Context);
        });
    }
}
