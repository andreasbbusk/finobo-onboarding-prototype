using Azure.Identity;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;
using FinoboPlatform.Infrastructure.Http;
using FinoboPlatform.Infrastructure.Telemetry.Sentry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Graph;

namespace FinoboPlatform.Infrastructure.Meetings;

/// <summary>Wires the meeting link's Graph calls. See <c>docs/api/modules/meetings.md</c>.</summary>
public static class MeetingsGraphStartup
{
    /// <summary>Registers the Graph scheduler and its free times refresh when both keys are set, and nothing otherwise, so the stub stays.</summary>
    /// <returns>The Graph client the scheduler calls through, for the invitations to share; null where none is registered.</returns>
    public static GraphServiceClient? AddPlatformMeetingsGraph(this IServiceCollection services, MeetingsGraphOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);

        if (!options.HasKeys)
        {
            return null;
        }

        // The API's own identity, not AZURE_CLIENT_ID's, which the web app and the mail router share. One client,
        // so every call waits in the same mailbox queue, and Graph's token cache survives.
        var credential = new ManagedIdentityCredential(ManagedIdentityId.FromUserAssignedClientId(options.ManagedIdentityClientId.Trim()));
        var graph = new GraphServiceClient(GraphHttp(), credential);
        services.AddPlatformMeetingsGraph(options.ConsultantGroupId.Trim(), graph);

        // Here rather than with the scheduler, so a test host over a scripted Graph starts no run against it.
        services.AddPlatformCronMonitoring();
        services.AddPlatformIssueReporting();
        services.AddHostedService<MeetingFreeTimesRefresh>();

        return graph;
    }

    /// <summary>Registers the Graph scheduler over <paramref name="graph"/>: the managed identity's client, or a test's scripted one.</summary>
    internal static void AddPlatformMeetingsGraph(this IServiceCollection services, string consultantGroupId, GraphServiceClient graph)
    {
        // A singleton, so the scheduler's cache survives and the refresh fills the one every request reads.
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(container => new GraphMeetingScheduler(
            graph,
            consultantGroupId,
            Random.Shared,
            container.GetRequiredService<TimeProvider>(),
            container.GetRequiredService<ILogger<GraphMeetingScheduler>>()));
        services.TryAddSingleton<IMeetingScheduler>(container => container.GetRequiredService<GraphMeetingScheduler>());
    }

    /// <summary>Graph's own middleware with the mailbox queue added, over <paramref name="finalHandler"/> or the platform's own.</summary>
    // Inside the retry handler, so a resend waiting out Retry-After holds no slot.
    internal static HttpClient GraphHttp(HttpMessageHandler? finalHandler = null) =>
        GraphPipeline.With(new MailboxQueueHandler(), finalHandler);
}
