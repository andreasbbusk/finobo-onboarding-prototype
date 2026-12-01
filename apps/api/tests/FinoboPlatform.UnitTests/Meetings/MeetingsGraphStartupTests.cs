using System.Reflection;
using Azure.Messaging.ServiceBus;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.Infrastructure.Meetings;
using FinoboPlatform.Infrastructure.ServiceBus;
using FinoboPlatform.UnitTests.Support.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Graph;
using Xunit;

namespace FinoboPlatform.UnitTests.Meetings;

/// <summary>The meeting link's Graph wiring and the invitations' on top of it, as the API registers them.</summary>
public sealed class MeetingsGraphStartupTests
{
    private const string InvitationQueueName = "sbq-meeting-invitations";

    private const int MaxDeliveryCount = 6;

    private static readonly MeetingsGraphOptions GraphOptions = new()
    {
        ManagedIdentityClientId = "3f1d2c4b-0000-4000-8000-000000000001",
        ConsultantGroupId = "8f6c1e52-3a4b-4c7d-9e0f-112233445566",
    };

    [Fact]
    public void The_registered_scheduler_sends_through_the_mailbox_queue()
    {
        using var services = SchedulerServices();

        var scheduler = services.GetRequiredService<IMeetingScheduler>();

        Assert.Contains(Pipeline(scheduler), handler => handler is MailboxQueueHandler);
    }

    // Its free-times cache lives in the instance, so every request has to get the same one.
    [Fact]
    public void Every_request_gets_the_same_scheduler()
    {
        using var services = SchedulerServices();
        using var firstRequest = services.CreateScope();
        using var secondRequest = services.CreateScope();

        Assert.Same(
            firstRequest.ServiceProvider.GetRequiredService<IMeetingScheduler>(),
            secondRequest.ServiceProvider.GetRequiredService<IMeetingScheduler>());
    }

    [Fact]
    public async Task The_invitations_use_their_own_queue_and_patch_through_the_schedulers_graph_client_and_its_mailbox_queue()
    {
        await using var services = Services(InvitationQueueName);
        await using var scope = services.CreateAsyncScope();

        var processor = Assert.Single(services.GetServices<IHostedService>().OfType<MeetingInvitationProcessor>());
        var receiver = (ServiceBusProcessor)FieldOfType(processor, typeof(ServiceBusProcessor));
        var invitations = scope.ServiceProvider.GetRequiredService<IMeetingInvitations>();

        Assert.Same(
            FieldOfType(services.GetRequiredService<IMeetingScheduler>(), typeof(GraphServiceClient)),
            FieldOfType(FieldOfType(processor, typeof(MeetingInvitationSettlement)), typeof(GraphServiceClient)));
        Assert.Equal((InvitationQueueName, InvitationQueueName), (((ServiceBusSender)FieldOfType(invitations, typeof(ServiceBusSender))).EntityPath, receiver.EntityPath));

        // A backoff holds its message's lock and its call, so the lock outlasts the longest wait and others still run.
        Assert.True(receiver.MaxAutoLockRenewalDuration > Redelivery.Backoff(MaxDeliveryCount - 1) && receiver.MaxConcurrentCalls > 1);
    }

    [Fact]
    public void Invitations_without_the_queues_delivery_count_fail_the_start()
    {
        var startFailure = Assert.Throws<InvalidOperationException>(() => Services(InvitationQueueName, maxDeliveryCount: 0));

        Assert.Contains("Meetings:Invitations:MaxDeliveryCount", startFailure.Message, StringComparison.Ordinal);
    }

    // The free times refresh runs wherever Graph does, queue or not.
    [Theory]
    [InlineData(InvitationQueueName, true)]
    [InlineData(null, false)]
    public async Task The_invitations_sender_processor_and_purge_are_registered_only_where_a_queue_is_named(string? queueName, bool registered)
    {
        await using var services = Services(queueName);
        await using var scope = services.CreateAsyncScope();
        Type[] hostedServiceTypes = registered
            ? [typeof(MeetingFreeTimesRefresh), typeof(MeetingInvitationProcessor), typeof(DeadLetterPurge)]
            : [typeof(MeetingFreeTimesRefresh)];

        Assert.Equal(registered ? typeof(ServiceBusMeetingInvitations) : null, scope.ServiceProvider.GetService<IMeetingInvitations>()?.GetType());
        Assert.Equal(hostedServiceTypes, services.GetServices<IHostedService>().Select(service => service.GetType()));
        Assert.Equal(registered ? [InvitationQueueName] : [], services.GetServices<PurgeTarget>().Select(target => target.QueueName));
    }

    // Validated as a Development host is; the Service Bus client is IAsyncDisposable only. A recording cron monitor, since Sentry's needs the SDK's hub.
    private static ServiceProvider Services(string? queueName, int maxDeliveryCount = MaxDeliveryCount)
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddScoped<IIssueReporter, RecordingIssueReporter>()
            .AddSingleton<ICronMonitor>(new RecordingCronMonitor());
        var graph = services.AddPlatformMeetingsGraph(GraphOptions);
        services.AddPlatformMeetingInvitations(
            graph,
            new MeetingInvitationsOptions
            {
                ServiceBusNamespace = "sbns-test-platform-finobo.servicebus.windows.net",
                QueueName = queueName,
                MaxDeliveryCount = maxDeliveryCount,
            },
            new ScriptedCredential("token"));

        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    private static ServiceProvider SchedulerServices()
    {
        var services = new ServiceCollection()
            .AddSingleton(TimeProvider.System)
            .AddSingleton<ILogger<GraphMeetingScheduler>>(new RecordingLogger<GraphMeetingScheduler>());
        services.AddPlatformMeetingsGraph(GraphOptions);

        return services.BuildServiceProvider();
    }

    // Neither the scheduler, Kiota's adapter nor HttpClient publishes what it holds, so each is read by its field's type.
    private static IEnumerable<HttpMessageHandler> Pipeline(IMeetingScheduler scheduler)
    {
        var graph = (GraphServiceClient)FieldOfType(scheduler, typeof(GraphServiceClient));
        var http = (HttpClient)FieldOfType(graph.RequestAdapter, typeof(HttpClient));

        for (var handler = (HttpMessageHandler?)FieldOfType(http, typeof(HttpMessageHandler)); handler is not null; handler = (handler as DelegatingHandler)?.InnerHandler)
        {
            yield return handler;
        }
    }

    private static object FieldOfType(object owner, Type type)
    {
        for (var declaring = owner.GetType(); declaring is not null; declaring = declaring.BaseType)
        {
            var field = declaring.GetFields(BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .FirstOrDefault(candidate => candidate.FieldType == type);

            if (field?.GetValue(owner) is { } value)
            {
                return value;
            }
        }

        throw new InvalidOperationException($"{owner.GetType().Name} holds no {type.Name}.");
    }
}
