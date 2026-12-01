using FinoboPlatform.Api.Telemetry;
using FinoboPlatform.Core.HubSpotUpload;
using FinoboPlatform.Core.HubSpotUpload.Interfaces;
using FinoboPlatform.Core.Modules.Meetings;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;
using FinoboPlatform.Core.Telemetry;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.Infrastructure.Telemetry.Sentry;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinoboPlatform.Api.Modules.Meetings;

/// <summary>Registers what the meetings endpoints resolve.</summary>
internal static class MeetingsModuleStartup
{
    /// <summary>Registers the clock, the null HubSpot upload, the scheduler, the invitations, issue reporting and the two meetings services.</summary>
    internal static void AddMeetingsModule(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.TryAddSingleton(TimeProvider.System);

        // TryAdd, so a real upload registered ahead of the module replaces the one that drops every booking.
        builder.Services.TryAddSingleton<IHubSpotUpload, NullHubSpotUpload>();

        // The prototype books against the stub's consultants, and no invitation is mailed.
        builder.Services.TryAddSingleton<IMeetingScheduler, StubMeetingScheduler>();
        builder.Services.TryAddSingleton<IMeetingInvitations, NullMeetingInvitations>();

        builder.Services.AddPlatformIssueReporting();
        builder.Services.AddRequestAnalytics();
        AddEmailKey(builder);

        // A factory: the email key exists only with its secret and the repository only with a database, so the
        // plain form would fail host start. Without either, a booking answers 500 before the scheduler is asked.
        builder.Services.TryAddScoped(scope => new MeetingsService(
            scope.GetRequiredService<IMeetingScheduler>(),
            scope.GetRequiredService<IMeetingBookingRepository>(),
            scope.GetRequiredService<IMeetingClosedDayRepository>(),
            scope.GetRequiredService<IFinoboConsultantRepository>(),
            scope.GetRequiredService<IMeetingInvitations>(),
            scope.GetRequiredService<IHubSpotUpload>(),
            scope.GetRequiredService<MeetingEmailKey>(),
            scope.GetRequiredService<IIssueReporter>(),
            scope.GetRequiredService<RequestAnalyticsService>(),
            scope.GetRequiredService<TimeProvider>(),
            scope.GetRequiredService<ILogger<MeetingsService>>()));

        // A factory for the same reason: the closed days, the attempts and the consultants exist only with a database.
        builder.Services.TryAddScoped(scope => new MeetingSlotsService(
            scope.GetRequiredService<IMeetingScheduler>(),
            scope.GetRequiredService<IMeetingClosedDayRepository>(),
            scope.GetRequiredService<IMeetingBookingRepository>(),
            scope.GetRequiredService<IFinoboConsultantRepository>(),
            scope.GetRequiredService<TimeProvider>()));
    }

    private static void AddEmailKey(WebApplicationBuilder builder)
    {
        var secret = builder.Configuration
            .GetSection(MeetingsOptions.SectionName)
            .Get<MeetingsOptions>()
            ?.EmailKeySecret
            ?.Trim();

        if (secret is { Length: > 0 })
        {
            builder.Services.TryAddSingleton(new MeetingEmailKey(secret));
        }
    }
}
