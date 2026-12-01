using Azure.Core;
using Azure.Messaging.ServiceBus;
using FinoboPlatform.Core.HubSpotUpload.Interfaces;
using FinoboPlatform.HubSpotUpload.HubSpot;
using FinoboPlatform.HubSpotUpload.ServiceBus;
using FinoboPlatform.Infrastructure.Meetings;
using FinoboPlatform.Infrastructure.ServiceBus;
using FinoboPlatform.Infrastructure.Telemetry.Sentry;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinoboPlatform.HubSpotUpload;

/// <summary>Registers the HubSpot upload over Service Bus. See <c>docs/api/shared/hubspot-upload.md</c>.</summary>
public static class HubSpotUploadStartup
{
    /// <summary>
    /// Registers the Service Bus upload and the processor that writes its queue to HubSpot where both
    /// <c>HubSpotUpload</c> settings name a queue and HubSpot has an access token, and nothing otherwise, plus the
    /// consultant sync where both Graph keys are set too. Call it before the module whose null port it replaces.
    /// </summary>
    /// <param name="credential">Signs in to Service Bus; the namespace takes no connection string.</param>
    /// <param name="hubSpotTransportRegistered">What <c>AddPlatformHubSpot</c> returned.</param>
    /// <exception cref="InvalidOperationException">
    /// <c>HubSpotUpload:ServiceBusNamespace</c> is not a host name, or <c>HubSpotUpload:MaxDeliveryCount</c> is missing.
    /// </exception>
    public static IServiceCollection AddHubSpotUpload(
        this IServiceCollection services,
        IConfiguration configuration,
        TokenCredential credential,
        bool hubSpotTransportRegistered)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(credential);

        var options = new HubSpotUploadOptions();
        configuration.GetSection(HubSpotUploadOptions.SectionName).Bind(options);

        // A queue with nobody to write to would carry contacts through Service Bus for nothing.
        if (!options.HasServiceBus || !hubSpotTransportRegistered)
        {
            return services;
        }

        // The client is built on first use, so a namespace it refuses would fail every lead rather than the start.
        if (Uri.CheckHostName(HostName(options.ServiceBusNamespace)) == UriHostNameType.Unknown)
        {
            throw new InvalidOperationException("HubSpotUpload:ServiceBusNamespace must be a host name.");
        }

        // The settlement gives up on the queue's last delivery, so without the count it would give up on another one.
        if (options.MaxDeliveryCount < 1)
        {
            throw new InvalidOperationException("HubSpotUpload:MaxDeliveryCount must be the queue's maxDeliveryCount.");
        }

        services.AddPlatformIssueReporting();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(options);
        services.AddSingleton(_ => new ServiceBusClient(options.ServiceBusNamespace, credential));
        services.AddSingleton(provider => provider.GetRequiredService<ServiceBusClient>().CreateSender(options.QueueName));

        // Scoped, as the issue reporter it reports through is.
        services.TryAddScoped<IHubSpotUpload, ServiceBusHubSpotUpload>();

        services.TryAddSingleton(provider => provider.GetRequiredService<ServiceBusClient>()
            .CreateSessionProcessor(options.QueueName, ServiceBusUploadProcessor.Options(options.MaxDeliveryCount)));
        services.TryAddSingleton<ServiceBusSettlement>();
        services.TryAddTransient<ContactWriteHandler>();
        services.TryAddSingleton<HubSpotCallBudget>();

        // A factory: ValidateOnBuild would demand the consultant repository, which exists only with a connection string.
        services.TryAddTransient(provider => ActivatorUtilities.CreateInstance<ConsultantOwnerLookup>(provider));
        services.AddHostedService<ServiceBusUploadProcessor>();
        services.AddSingleton(provider => new PurgeTarget(provider.GetRequiredService<ServiceBusClient>(), options.QueueName));
        services.AddPlatformCronMonitoring();
        services.AddHostedService<DeadLetterPurge>();
        AddConsultantSync(services, configuration);

        return services;
    }

    // Only with Graph: the stub's two consultants are no one, and only Graph lists the group whose rows the upload reads.
    private static void AddConsultantSync(IServiceCollection services, IConfiguration configuration)
    {
        var graph = configuration.GetSection(MeetingsGraphOptions.SectionName).Get<MeetingsGraphOptions>() ?? new MeetingsGraphOptions();

        if (graph.HasKeys)
        {
            services.AddHostedService(provider => ActivatorUtilities.CreateInstance<ConsultantSync>(provider, graph.ActivateConsultants));
        }
    }

    // The client also takes the namespace as a URI, of any scheme, and keeps only its host.
    private static string HostName(string @namespace) =>
        Uri.TryCreate(@namespace, UriKind.Absolute, out var uri) && uri.Host.Length > 0 ? uri.Host : @namespace;
}
