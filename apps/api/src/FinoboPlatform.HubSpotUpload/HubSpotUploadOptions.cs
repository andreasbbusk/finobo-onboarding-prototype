using System.Diagnostics.CodeAnalysis;

namespace FinoboPlatform.HubSpotUpload;

/// <summary>Where the upload queue is.</summary>
internal sealed class HubSpotUploadOptions
{
    /// <summary>Configuration section this binds from.</summary>
    internal const string SectionName = "HubSpotUpload";

    /// <summary>The namespace's host name, without a scheme.</summary>
    public string? ServiceBusNamespace { get; set; }

    /// <summary>The session-enabled queue.</summary>
    public string? QueueName { get; set; }

    /// <summary>The queue's <c>maxDeliveryCount</c>, which <c>bicep/api.bicep</c> passes on from the queue's own.</summary>
    public int MaxDeliveryCount { get; set; }

    /// <summary>Whether both settings name a queue.</summary>
    [MemberNotNullWhen(true, nameof(ServiceBusNamespace), nameof(QueueName))]
    internal bool HasServiceBus =>
        !string.IsNullOrWhiteSpace(ServiceBusNamespace) && !string.IsNullOrWhiteSpace(QueueName);
}
