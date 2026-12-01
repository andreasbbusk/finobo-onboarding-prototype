using System.Reflection;
using FinoboPlatform.Api.Modules.Meetings;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Modules.Meetings;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Meetings;

/// <summary>The meetings module books against the stub's consultants and mails no invitation, in every environment.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class MeetingsModuleStartupTests
{
    [Fact]
    public async Task The_scheduler_is_the_stub()
    {
        await using var host = PlatformApiHost.Start();

        Assert.IsType<StubMeetingScheduler>(host.Services.GetRequiredService<IMeetingScheduler>());
    }

    // Development validates scopes, so a scoped service the singleton stub captures fails here.
    [Fact]
    public async Task A_request_resolves_the_service_with_the_null_invitations_where_scopes_are_validated()
    {
        await using var host = PlatformApiHost.Start(
            new Dictionary<string, string?>
            {
                [$"{MeetingsOptions.SectionName}:{nameof(MeetingsOptions.EmailKeySecret)}"] = "contract-suite-meetings-key",
            },
            "Development",
            services =>
            {
                services.AddSingleton<IMeetingBookingRepository>(new RecordingMeetingBookingRepository());
                services.AddSingleton<IMeetingClosedDayRepository>(new ScriptedMeetingClosedDayRepository());
                services.AddSingleton<IFinoboConsultantRepository>(new ScriptedFinoboConsultantRepository());
            });

        using var scope = host.Services.CreateScope();

        Assert.IsType<NullMeetingInvitations>(Field<IMeetingInvitations>(scope.ServiceProvider.GetRequiredService<MeetingsService>()));
    }

    // The service publishes none of its collaborators, so the one it holds is read by its field's type.
    private static T Field<T>(object owner) =>
        (T)owner.GetType().GetFields(BindingFlags.NonPublic | BindingFlags.Instance).Single(field => field.FieldType == typeof(T)).GetValue(owner)!;
}
