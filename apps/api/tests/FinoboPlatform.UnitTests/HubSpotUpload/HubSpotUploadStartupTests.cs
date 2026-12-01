using System.Globalization;
using FinoboPlatform.Core.HubSpotUpload.Interfaces;
using FinoboPlatform.Core.Modules.Meetings.Interfaces;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.HubSpotUpload;
using FinoboPlatform.HubSpotUpload.HubSpot;
using FinoboPlatform.HubSpotUpload.ServiceBus;
using FinoboPlatform.Infrastructure.HubSpot;
using FinoboPlatform.Infrastructure.ServiceBus;
using FinoboPlatform.UnitTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Hosts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace FinoboPlatform.UnitTests.HubSpotUpload;

public sealed class HubSpotUploadStartupTests
{
    private const string Namespace = "sbns-dev-platform-finobo.servicebus.windows.net";

    private const string Queue = "sbq-hubspot-upload";

    [Theory]
    [InlineData(Namespace, Queue, "test-token", true)]
    [InlineData("sb://" + Namespace + "/", Queue, "test-token", true)]
    [InlineData(null, Queue, "test-token", false)]
    [InlineData("  ", Queue, "test-token", false)]
    [InlineData(Namespace, null, "test-token", false)]
    [InlineData(Namespace, Queue, null, false)]
    public async Task Registers_the_upload_its_processor_and_its_purge_only_where_both_settings_name_a_queue_and_hubspot_has_a_token(
        string? @namespace,
        string? queue,
        string? accessToken,
        bool registered)
    {
        var services = Services(Settings(@namespace, queue), accessToken);

        // Validated as a Development host is, and disposed async, as the Service Bus client is IAsyncDisposable only.
        await using var provider = services
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        await using var scope = provider.CreateAsyncScope();

        Assert.Equal(
            registered ? typeof(ServiceBusHubSpotUpload) : null,
            scope.ServiceProvider.GetService<IHubSpotUpload>()?.GetType());
        Type?[] expectedHostedServices = registered ? [typeof(ServiceBusUploadProcessor), typeof(DeadLetterPurge)] : [];
        Assert.Equal(expectedHostedServices, services.Where(service => service.ServiceType == typeof(IHostedService)).Select(service => service.ImplementationType));
        Assert.Equal(registered ? [Queue] : [], provider.GetServices<PurgeTarget>().Select(target => target.QueueName));
    }

    // Scoped as the application registers the two, so a lookup held past its message's scope fails here.
    [Fact]
    public async Task The_handler_resolves_per_message_scope_over_the_scoped_issue_reporter_and_consultant_repository()
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddScoped<IIssueReporter, RecordingIssueReporter>()
            .AddScoped<IFinoboConsultantRepository, ScriptedFinoboConsultantRepository>();
        var transportRegistered = services.AddPlatformHubSpot(new HubSpotOptions { AccessToken = "test-token" });
        services.AddHubSpotUpload(Settings(Namespace, Queue), new ScriptedCredential("token"), transportRegistered);

        await using var provider = services
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        await using var scope = provider.CreateAsyncScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ContactWriteHandler>());
        Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<ContactWriteHandler>());
    }

    [Fact]
    public void A_namespace_the_service_bus_client_would_refuse_fails_the_start()
    {
        var refused = Assert.Throws<InvalidOperationException>(() => Services(Settings(Namespace + " ", Queue)));

        Assert.Contains("HubSpotUpload:ServiceBusNamespace", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_processor_without_the_queues_delivery_count_fails_the_start()
    {
        var refused = Assert.Throws<InvalidOperationException>(() => Services(Settings(Namespace, Queue, maxDeliveryCount: null)));

        Assert.Contains("HubSpotUpload:MaxDeliveryCount", refused.Message, StringComparison.Ordinal);
    }

    private static IConfiguration Settings(
        string? @namespace,
        string? queue,
        int? maxDeliveryCount = HubSpotTestHost.MaxDeliveryCount) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["HubSpotUpload:ServiceBusNamespace"] = @namespace,
                ["HubSpotUpload:QueueName"] = queue,
                ["HubSpotUpload:MaxDeliveryCount"] = maxDeliveryCount?.ToString(CultureInfo.InvariantCulture),
            })
            .Build();

    // Over the transport registration Program.cs makes, so the processor's HubSpot calls resolve.
    private static IServiceCollection Services(IConfiguration configuration, string? accessToken = "test-token")
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IIssueReporter, RecordingIssueReporter>();
        var transportRegistered = services.AddPlatformHubSpot(new HubSpotOptions { AccessToken = accessToken });

        return services.AddHubSpotUpload(configuration, new ScriptedCredential("token"), transportRegistered);
    }
}
