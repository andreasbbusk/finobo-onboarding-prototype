using FinoboPlatform.Api;
using FinoboPlatform.Api.Modules.Meetings;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>
/// The real application with what the meetings endpoints need beyond it: the email key, an attempt log in memory, no
/// closed days, every consultant bookable, and <see cref="ScriptedPhoneVerifiedProofReader.SignedToken"/> read as <see cref="OnboardingApiHost.LiveProof"/>.
/// </summary>
internal static class MeetingsApiHost
{
    /// <summary>The configuration key the email key's secret binds from.</summary>
    private static readonly string EmailKeySecretKey = $"{MeetingsOptions.SectionName}:{nameof(MeetingsOptions.EmailKeySecret)}";

    /// <summary>Starts the application with the meetings endpoints' seams.</summary>
    /// <param name="services">Applied after the seams, so a test can replace the scheduler, the closed days, the consultants or the upload.</param>
    /// <param name="overKestrel">Serves on a loopback port, so a response's completion callbacks run as in production.</param>
    internal static PlatformApiHost Start(
        RecordingMeetingBookingRepository? attempts = null,
        Action<IServiceCollection>? services = null,
        string environmentName = PlatformEnvironments.Test,
        bool overKestrel = false) =>
        PlatformApiHost.Start(
            new Dictionary<string, string?> { [EmailKeySecretKey] = "contract-suite-meetings-key" },
            environmentName,
            collection =>
            {
                collection.AddSingleton<IMeetingBookingRepository>(attempts ?? new RecordingMeetingBookingRepository());
                collection.AddSingleton<IMeetingClosedDayRepository>(new ScriptedMeetingClosedDayRepository());
                collection.AddSingleton<IFinoboConsultantRepository>(new ScriptedFinoboConsultantRepository());
                collection.AddSingleton<IPhoneVerifiedProofReader>(new ScriptedPhoneVerifiedProofReader(OnboardingApiHost.LiveProof()));
                services?.Invoke(collection);
            },
            overKestrel);
}
