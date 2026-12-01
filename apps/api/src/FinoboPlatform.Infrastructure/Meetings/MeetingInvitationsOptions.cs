using System.Diagnostics.CodeAnalysis;

namespace FinoboPlatform.Infrastructure.Meetings;

/// <summary>Where the meeting invitations' queue is.</summary>
public sealed class MeetingInvitationsOptions
{
    /// <summary>Configuration section this binds from.</summary>
    public const string SectionName = "Meetings:Invitations";

    /// <summary>The key the invitations' Service Bus client and sender are registered under, apart from the HubSpot upload's.</summary>
    internal const string ServiceBusKey = "meeting-invitations";

    /// <summary>The namespace's host name, without a scheme.</summary>
    public string? ServiceBusNamespace { get; set; }

    /// <summary>The queue.</summary>
    public string? QueueName { get; set; }

    /// <summary>The queue's <c>maxDeliveryCount</c>, which <c>bicep/api.bicep</c> passes on from the queue's own.</summary>
    public int MaxDeliveryCount { get; set; }

    /// <summary>Whether both settings name a queue.</summary>
    [MemberNotNullWhen(true, nameof(ServiceBusNamespace), nameof(QueueName))]
    internal bool HasServiceBus =>
        !string.IsNullOrWhiteSpace(ServiceBusNamespace) && !string.IsNullOrWhiteSpace(QueueName);
}
