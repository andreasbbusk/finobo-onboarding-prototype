using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.ContractTests.Support.Hosts;
using FinoboPlatform.Core.HubSpotUpload;
using FinoboPlatform.Core.HubSpotUpload.Interfaces;
using FinoboPlatform.HubSpotUpload.HubSpot;
using FinoboPlatform.HubSpotUpload.ServiceBus;
using FinoboPlatform.Infrastructure.Meetings;
using FinoboPlatform.Infrastructure.ServiceBus;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace FinoboPlatform.ContractTests.HubSpotUpload;

[Collection(PlatformHostSuite.Name)]
public sealed class HubSpotUploadHostTests
{
    // Through Program.cs, whose order is what lets the upload's TryAdd win over the onboarding module's null.
    [Theory]
    [InlineData("test-token", typeof(ServiceBusHubSpotUpload), true)]
    [InlineData("", typeof(NullHubSpotUpload), false)]
    public async Task With_a_queue_the_api_queues_and_receives_leads_only_where_hubspot_has_an_access_token(
        string accessToken,
        Type upload,
        bool receives)
    {
        List<ServiceDescriptor> receivers = [];
        await using var host = PlatformApiHost.Start(
            new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["HubSpot:AccessToken"] = accessToken,
                ["HubSpot:PortalId"] = "149544227",
                ["HubSpotUpload:ServiceBusNamespace"] = "sbns-test-platform-finobo.servicebus.windows.net",
                ["HubSpotUpload:QueueName"] = "sbq-hubspot-upload",
                ["HubSpotUpload:MaxDeliveryCount"] = "6",
            },
            services: services =>
            {
                // Taken out before the host starts, so no receiver dials the made-up namespace.
                receivers = [.. services.Where(service =>
                    service.ImplementationType == typeof(ServiceBusUploadProcessor) || service.ImplementationType == typeof(DeadLetterPurge))];
                receivers.ForEach(service => services.Remove(service));
            });
        await using var scope = host.Services.CreateAsyncScope();

        Assert.IsType(upload, scope.ServiceProvider.GetRequiredService<IHubSpotUpload>());
        Assert.Equal(receives ? 2 : 0, receivers.Count);
    }

    // Development validates scopes, as dev and every preview do, so a sync taking a scoped service from the root fails here.
    [Fact]
    public async Task With_graph_the_api_builds_the_consultant_sync_where_scopes_are_validated()
    {
        List<ServiceDescriptor> hostedServices = [];
        await using var host = PlatformApiHost.Start(
            new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["HubSpot:AccessToken"] = "test-token",
                ["HubSpot:PortalId"] = "149544227",
                ["HubSpotUpload:ServiceBusNamespace"] = "sbns-test-platform-finobo.servicebus.windows.net",
                ["HubSpotUpload:QueueName"] = "sbq-hubspot-upload",
                ["HubSpotUpload:MaxDeliveryCount"] = "6",
                [$"{MeetingsGraphOptions.SectionName}:{nameof(MeetingsGraphOptions.ManagedIdentityClientId)}"] = "4b2f1c0e-5d6a-4e7b-8c9d-0a1b2c3d4e5f",
                [$"{MeetingsGraphOptions.SectionName}:{nameof(MeetingsGraphOptions.ConsultantGroupId)}"] = "8f6c1e52-3a4b-4c7d-9e0f-112233445566",
            },
            Environments.Development,
            services =>
            {
                // Taken out before the host starts, so nothing dials the made-up namespace or Graph.
                hostedServices = [.. services.Where(service => service.ImplementationType == typeof(ServiceBusUploadProcessor)
                    || service.ImplementationType == typeof(DeadLetterPurge)
                    || service.ImplementationFactory?.Method.ReturnType == typeof(ConsultantSync)
                    || service.ImplementationType == typeof(MeetingFreeTimesRefresh))];
                hostedServices.ForEach(service => services.Remove(service));
            });

        var sync = hostedServices.Single(service => service.ImplementationFactory?.Method.ReturnType == typeof(ConsultantSync));

        Assert.IsType<ConsultantSync>(sync.ImplementationFactory!(host.Services));
    }
}
