using Azure.Core;
using Azure.Messaging.ServiceBus;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;
using FinoboPlatform.Infrastructure.ServiceBus;
using FinoboPlatform.Infrastructure.Telemetry.Sentry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Graph;

namespace FinoboPlatform.Infrastructure.Meetings;

/// <summary>Wires the meeting invitations' queue: its sender, its processor and the purge of its dead letters. See <c>docs/api/modules/meetings.md</c>.</summary>
public static class MeetingInvitationsStartup
{
    /// <summary>Registers the invitations where Graph is registered and both settings name a queue, and nothing otherwise.</summary>
    /// <param name="graph">What <c>AddPlatformMeetingsGraph</c> returned, which the processor calls through.</param>
    /// <param name="credential">Signs in to Service Bus; the namespace takes no connection string.</param>
    /// <exception cref="InvalidOperationException"><c>Meetings:Invitations:MaxDeliveryCount</c> is missing.</exception>
    public static IServiceCollection AddPlatformMeetingInvitations(
        this IServiceCollection services,
        GraphServiceClient? graph,
        MeetingInvitationsOptions options,
        TokenCredential credential)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(credential);

        if (graph is null || !options.HasServiceBus)
        {
            return services;
        }

        // The settlement gives up on the queue's last delivery, so without the count it would give up on another one.
        if (options.MaxDeliveryCount < 1)
        {
            throw new InvalidOperationException("Meetings:Invitations:MaxDeliveryCount must be the queue's maxDeliveryCount.");
        }

        // Keyed, so the HubSpot upload's own client, sender and processor in the same container stay its own.
        const string key = MeetingInvitationsOptions.ServiceBusKey;
        var queueName = options.QueueName;

        services.AddPlatformIssueReporting();
        services.TryAddSingleton(TimeProvider.System);
        services.AddKeyedSingleton(key, (_, _) => new ServiceBusClient(options.ServiceBusNamespace, credential));
        services.AddKeyedSingleton(key, (container, _) => container.GetRequiredKeyedService<ServiceBusClient>(key).CreateSender(queueName));

        // Scoped, as the issue reporter it reports through is.
        services.TryAddScoped<IMeetingInvitations, ServiceBusMeetingInvitations>();
        AddReceiver(services, graph, queueName, options.MaxDeliveryCount);

        return services;
    }

    // The processor that settles each message through the scheduler's Graph client, and the purge of the queue's dead letters.
    private static void AddReceiver(IServiceCollection services, GraphServiceClient graph, string queueName, int maxDeliveryCount)
    {
        const string key = MeetingInvitationsOptions.ServiceBusKey;

        services.AddKeyedSingleton(key, (container, _) => container.GetRequiredKeyedService<ServiceBusClient>(key)
            .CreateProcessor(queueName, MeetingInvitationProcessor.Options(maxDeliveryCount)));
        services.AddHostedService(container => new MeetingInvitationProcessor(
            container.GetRequiredKeyedService<ServiceBusProcessor>(key),
            new MeetingInvitationSettlement(
                graph,
                maxDeliveryCount,
                container.GetRequiredService<IServiceScopeFactory>(),
                container.GetRequiredService<TimeProvider>(),
                container.GetRequiredService<ILogger<MeetingInvitationSettlement>>()),
            container.GetRequiredService<IServiceScopeFactory>(),
            container.GetRequiredService<ILogger<MeetingInvitationProcessor>>()));

        services.AddSingleton(container => new PurgeTarget(container.GetRequiredKeyedService<ServiceBusClient>(key), queueName));
        services.AddPlatformCronMonitoring();
        services.AddHostedService<DeadLetterPurge>();
    }
}
