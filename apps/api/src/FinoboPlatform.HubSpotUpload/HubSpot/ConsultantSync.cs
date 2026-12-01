using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Meetings;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.Infrastructure.HubSpot;
using FinoboPlatform.Infrastructure.Meetings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.HubSpotUpload.HubSpot;

/// <summary>Fills <c>platform.finobo_consultant</c> from the consultant group, their photos and HubSpot's owners, at start and then daily. See <c>docs/api/modules/meetings.md</c>.</summary>
/// <param name="activateConsultants">Whether an empty <c>active_from</c> is filled with today's Copenhagen date.</param>
internal sealed partial class ConsultantSync(
    IMeetingScheduler scheduler,
    HubSpotCallBudget budget,
    bool activateConsultants,
    IServiceScopeFactory scopes,
    TimeProvider clock,
    ILogger<ConsultantSync> logger) : BackgroundService
{
    /// <summary>Where HubSpot finds an owner by mail, which it matches regardless of case.</summary>
    internal const string OwnersPath = "crm/v3/owners/";

    /// <summary>Raised when Graph, the database or anything else stops a run.</summary>
    internal const string SyncFailedIssue = "The consultant sync failed, so the consultant table waits for its next run";

    /// <summary>Raised once per run in which HubSpot could not be asked for one or more owners.</summary>
    internal const string LookupFailedIssue = "The consultant sync could not look up a HubSpot owner, so the consultant waits for its next run";

    /// <summary>Raised once per run in which one or more photos could not be read from Graph or saved.</summary>
    internal const string PhotoFailedIssue = "The consultant sync could not read or save a consultant's photo, so their stored photo stays";

    /// <summary>How long one run waits for the next.</summary>
    internal static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    /// <summary>The lookup's name in the HubSpot client's log lines.</summary>
    private const string LookupOperation = "owners.lookup";

    /// <summary>Saves every member of the group with their photo and looks up each one without an owner id; throws only on a stop.</summary>
    internal async Task SyncAsync(CancellationToken stoppingToken)
    {
        // A scope per run, since the reporter, the repository and the HubSpot client are not singletons.
        await using var scope = scopes.CreateAsyncScope();
        var issues = scope.ServiceProvider.GetRequiredService<IIssueReporter>();

        try
        {
            var members = await scheduler.GetConsultantsAsync(stoppingToken);
            var (lookupFailures, photoFailures) = await SaveMembersAsync(scope.ServiceProvider, members, stoppingToken);

            LogSynced(members.Count, lookupFailures.Count, photoFailures.Count);

            if (lookupFailures is [.., var lastLookupFailure])
            {
                Report(issues, LookupFailedIssue, lastLookupFailure);
            }

            if (photoFailures is [.., var lastPhotoFailure])
            {
                Report(issues, PhotoFailedIssue, lastPhotoFailure);
            }
        }
        catch (Exception failure) when (!stoppingToken.IsCancellationRequested)
        {
            // Deliberately wide: an escaping exception stops the API, and the next run is the retry.
            Report(issues, SyncFailedIssue, failure);
        }
    }

    /// <summary>Syncs at start, then once per interval until the API stops.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, clock);

        // At start too, since a preview's database is new after each deploy.
        do
        {
            await SyncAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>The issue's context: the type, HubSpot's kind and status, and Graph's statuses, error code and message.</summary>
    // Never a HubSpot or database message, which can name the consultant; the Graph cause keeps Graph's message, since only it says what failed.
    private static Dictionary<string, object?> IssueContext(Exception failure)
    {
        var context = new Dictionary<string, object?>(StringComparer.Ordinal) { ["exceptionType"] = failure.GetType().Name };

        switch (failure)
        {
            case HubSpotException hubSpot:
                context["kind"] = hubSpot.Kind.ToString();
                context["status"] = hubSpot.Status;
                break;
            case { InnerException: GraphFailureException graph }:
                context["cause"] = graph.Message;
                break;
            case { InnerException: { } inner }:
                context["causeType"] = inner.GetType().Name;
                break;
        }

        return context;
    }

    /// <summary>Saves each member, looks up each one left without an owner id and stores their photo; a failed lookup or photo leaves the rest to run.</summary>
    private async Task<(List<HubSpotException> LookupFailures, List<AppException> PhotoFailures)> SaveMembersAsync(
        IServiceProvider services,
        IReadOnlyList<MeetingConsultant> members,
        CancellationToken stoppingToken)
    {
        var consultants = services.GetRequiredService<IFinoboConsultantRepository>();
        var transport = services.GetRequiredService<HubSpotTransport>();
        var activeFrom = activateConsultants ? MeetingCalendar.DayOf(clock.GetUtcNow()) : (DateOnly?)null;
        List<HubSpotException> lookupFailures = [];
        List<AppException> photoFailures = [];

        foreach (var member in members)
        {
            if (await consultants.SaveMemberAsync(member, activeFrom, stoppingToken) is null
                && await LookUpOwnerAsync(transport, consultants, member, stoppingToken) is { } lookupFailure)
            {
                lookupFailures.Add(lookupFailure);
            }

            if (await SyncPhotoAsync(consultants, member, stoppingToken) is { } photoFailure)
            {
                photoFailures.Add(photoFailure);
            }
        }

        return (lookupFailures, photoFailures);
    }

    /// <summary>Stores the member's photo as Graph has it, none included; hands back the failure where Graph or the database failed.</summary>
    // A failure keeps the stored photo, since a consultant's photo almost never changes.
    private async Task<AppException?> SyncPhotoAsync(IFinoboConsultantRepository consultants, MeetingConsultant member, CancellationToken stoppingToken)
    {
        try
        {
            await consultants.SavePhotoAsync(member.Id, await scheduler.GetPhotoAsync(member.Id, stoppingToken), stoppingToken);

            return null;
        }
        catch (AppException failure) when (failure is BadGatewayException or InternalErrorException)
        {
            return failure;
        }
    }

    /// <summary>Asks HubSpot for the member's owner and stores the id it finds; hands back the failure where it could not ask.</summary>
    // Not found leaves the row without an owner id, so the next run asks again.
    private async Task<HubSpotException?> LookUpOwnerAsync(
        HubSpotTransport transport,
        IFinoboConsultantRepository consultants,
        MeetingConsultant member,
        CancellationToken stoppingToken)
    {
        // Graph lists only members with a mail, and the row just saved required one.
        var path = $"{OwnersPath}?email={Uri.EscapeDataString(member.Email!)}&limit=1";

        try
        {
            await budget.CallAsync(stoppingToken);
            var answer = await transport.SendAsync<Owners>(new HubSpotRequest(LookupOperation, HttpMethod.Get, path), stoppingToken);

            if (answer.Results is [var owner, ..])
            {
                await consultants.SaveOwnerIdAsync(member.Id, owner.Id, stoppingToken);
            }

            return null;
        }
        catch (HubSpotException failure)
        {
            return failure;
        }
    }

    /// <summary>Raises <paramref name="issue"/> for <paramref name="failure"/>, with a warning line beside it.</summary>
    private void Report(IIssueReporter issues, string issue, Exception failure)
    {
        LogFailed(issue, failure.GetType().Name, (failure as HubSpotException)?.Status);
        issues.CaptureError(issue, IssueContext(failure));
    }

    /// <summary>Logs a finished run with its counts only.</summary>
    [LoggerMessage(
        EventId = 106,
        Level = LogLevel.Information,
        Message = "The consultant sync saved {MemberCount} members, and {LookupFailureCount} owner lookups and {PhotoFailureCount} photos failed")]
    private partial void LogSynced(int memberCount, int lookupFailureCount, int photoFailureCount);

    /// <summary>Logs a failure with the issue's text, the exception type and HubSpot's status, and no identifier.</summary>
    [LoggerMessage(
        EventId = 107,
        Level = LogLevel.Warning,
        Message = "{Reason} {ExceptionType} {Status}")]
    private partial void LogFailed(string reason, string exceptionType, int? status);

    /// <summary>The owners HubSpot found by the mail, at most one.</summary>
    private sealed record Owners(IReadOnlyList<Owner>? Results);

    /// <summary>A HubSpot owner; only its id is read.</summary>
    private sealed record Owner(string Id);
}
