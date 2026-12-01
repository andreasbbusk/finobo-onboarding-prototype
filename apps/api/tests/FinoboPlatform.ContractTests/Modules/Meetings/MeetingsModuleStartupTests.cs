using System.Reflection;
using FinoboPlatform.Api;
using FinoboPlatform.Api.Modules.Meetings;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.Modules.Meetings;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;
using FinoboPlatform.Infrastructure.Meetings;
using FinoboPlatform.Infrastructure.ServiceBus;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace FinoboPlatform.ContractTests.Modules.Meetings;

/// <summary>Which scheduler the meetings endpoints answer from, by the two Graph keys, where its free times refresh runs, and which invitations the service hands bookings to.</summary>
[Collection(PlatformHostSuite.Name)]
public sealed class MeetingsModuleStartupTests
{
    private const string ClientId = "4b2f1c0e-5d6a-4e7b-8c9d-0a1b2c3d4e5f";

    private const string GroupId = "8f6c1e52-3a4b-4c7d-9e0f-112233445566";

    private static readonly string ClientIdKey =
        $"{MeetingsGraphOptions.SectionName}:{nameof(MeetingsGraphOptions.ManagedIdentityClientId)}";

    private static readonly string GroupIdKey =
        $"{MeetingsGraphOptions.SectionName}:{nameof(MeetingsGraphOptions.ConsultantGroupId)}";

    [Theory]
    [InlineData(null, null, false)]
    [InlineData(ClientId, null, false)]
    [InlineData(null, GroupId, false)]
    [InlineData(ClientId, " ", false)]
    [InlineData(ClientId, GroupId, true)]
    public async Task The_scheduler_reads_graph_and_refreshes_its_free_times_only_with_both_keys_set_and_is_the_stub_otherwise(
        string? clientId,
        string? groupId,
        bool readsGraph)
    {
        List<ServiceDescriptor> refreshes = [];
        await using var host = PlatformApiHost.Start(
            new Dictionary<string, string?> { [ClientIdKey] = clientId, [GroupIdKey] = groupId },
            services: services => refreshes = TakeOutTheRefresh(services));

        var scheduler = host.Services.GetRequiredService<IMeetingScheduler>();

        Assert.Equal(readsGraph ? typeof(GraphMeetingScheduler) : typeof(StubMeetingScheduler), scheduler.GetType());
        Assert.Equal(readsGraph ? 1 : 0, refreshes.Count);
    }

    // Development validates scopes, as dev and the previews run, so a scoped service the singleton captures fails here.
    [Fact]
    public async Task A_request_resolves_the_graph_scheduler_where_scopes_are_validated()
    {
        await using var host = PlatformApiHost.Start(
            new Dictionary<string, string?> { [ClientIdKey] = ClientId, [GroupIdKey] = GroupId },
            "Development",
            services => TakeOutTheRefresh(services));
        using var request = host.Services.CreateScope();

        Assert.IsType<GraphMeetingScheduler>(request.ServiceProvider.GetRequiredService<IMeetingScheduler>());
    }

    // From the root provider, as the host builds it at start; it fills the requests' cache only if it holds their scheduler.
    [Fact]
    public async Task The_free_times_refresh_resolves_where_scopes_are_validated_and_fills_the_scheduler_requests_read()
    {
        List<ServiceDescriptor> refreshes = [];
        await using var host = PlatformApiHost.Start(
            new Dictionary<string, string?> { [ClientIdKey] = ClientId, [GroupIdKey] = GroupId },
            "Development",
            services => refreshes = TakeOutTheRefresh(services));
        using var request = host.Services.CreateScope();

        var refresh = ActivatorUtilities.CreateInstance(host.Services, Assert.Single(refreshes).ImplementationType!);

        Assert.Same(request.ServiceProvider.GetRequiredService<IMeetingScheduler>(), Field<GraphMeetingScheduler>(refresh));
    }

    // Through Program.cs, whose order lets the real sender's TryAdd win over the module's null one.
    [Theory]
    [InlineData("sbq-meeting-invitations", typeof(ServiceBusMeetingInvitations))]
    [InlineData(null, typeof(NullMeetingInvitations))]
    public async Task With_graph_and_a_queue_the_service_queues_its_invitations_and_logs_them_otherwise(string? queueName, Type invitationType)
    {
        await using var host = StartWithInvitations(queueName, PlatformEnvironments.Test, receiverDescriptors: []);
        await using var scope = host.Services.CreateAsyncScope();

        var meetings = scope.ServiceProvider.GetRequiredService<MeetingsService>();

        Assert.IsType(invitationType, Field<IMeetingInvitations>(meetings));
    }

    // Development validates scopes, as dev and every preview do, so a singleton taking a scoped service from the root fails here.
    [Fact]
    public async Task In_development_the_invitation_services_resolve_with_scope_validation_on()
    {
        List<ServiceDescriptor> receiverDescriptors = [];
        await using var host = StartWithInvitations("sbq-meeting-invitations", Environments.Development, receiverDescriptors);
        await using var scope = host.Services.CreateAsyncScope();

        // From the root provider, as the host builds them at start; started, they would dial the made-up namespace.
        var hostedServices = receiverDescriptors.Select(descriptor => descriptor.ImplementationFactory?.Invoke(host.Services)
            ?? ActivatorUtilities.CreateInstance(host.Services, descriptor.ImplementationType!));

        Assert.Equal([typeof(MeetingInvitationProcessor), typeof(DeadLetterPurge)], hostedServices.Select(service => service.GetType()));
        Assert.IsType<ServiceBusMeetingInvitations>(Field<IMeetingInvitations>(scope.ServiceProvider.GetRequiredService<MeetingsService>()));
    }

    // Both Graph keys and the invitations' queue set; the receivers' registrations are moved into receiverDescriptors before the host starts.
    private static PlatformApiHost StartWithInvitations(string? queueName, string environmentName, List<ServiceDescriptor> receiverDescriptors) =>
        PlatformApiHost.Start(
            new Dictionary<string, string?>
            {
                [$"{MeetingsOptions.SectionName}:{nameof(MeetingsOptions.EmailKeySecret)}"] = "contract-suite-meetings-key",
                [ClientIdKey] = ClientId,
                [GroupIdKey] = GroupId,
                [$"{MeetingInvitationsOptions.SectionName}:{nameof(MeetingInvitationsOptions.ServiceBusNamespace)}"] = "sbns-test-platform-finobo.servicebus.windows.net",
                [$"{MeetingInvitationsOptions.SectionName}:{nameof(MeetingInvitationsOptions.QueueName)}"] = queueName,
                [$"{MeetingInvitationsOptions.SectionName}:{nameof(MeetingInvitationsOptions.MaxDeliveryCount)}"] = "6",
            },
            environmentName,
            services =>
            {
                services.AddSingleton<IMeetingBookingRepository>(new RecordingMeetingBookingRepository());
                services.AddSingleton<IMeetingClosedDayRepository>(new ScriptedMeetingClosedDayRepository());
                services.AddSingleton<IFinoboConsultantRepository>(new ScriptedFinoboConsultantRepository());

                // Taken out before the host starts, so no receiver dials the made-up namespace.
                receiverDescriptors.AddRange(services.Where(service =>
                    service.ImplementationType == typeof(DeadLetterPurge)
                    || service.ImplementationFactory?.Method.ReturnType == typeof(MeetingInvitationProcessor)));
                receiverDescriptors.ForEach(service => services.Remove(service));
                TakeOutTheRefresh(services);
            });

    // Taken out before the host starts, so no run asks Graph through an identity the suite does not have.
    private static List<ServiceDescriptor> TakeOutTheRefresh(IServiceCollection services)
    {
        List<ServiceDescriptor> refreshes = [.. services.Where(service => service.ImplementationType == typeof(MeetingFreeTimesRefresh))];
        refreshes.ForEach(service => services.Remove(service));

        return refreshes;
    }

    // The service publishes none of its collaborators, so the one it holds is read by its field's type.
    private static T Field<T>(object owner) =>
        (T)owner.GetType().GetFields(BindingFlags.NonPublic | BindingFlags.Instance).Single(field => field.FieldType == typeof(T)).GetValue(owner)!;
}
