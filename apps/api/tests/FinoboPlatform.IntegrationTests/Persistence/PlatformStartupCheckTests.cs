using FinoboPlatform.Api.Database;
using FinoboPlatform.Infrastructure.Persistence.Connection;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using FinoboPlatform.IntegrationTests.Harness;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FinoboPlatform.IntegrationTests.Persistence;

/// <summary>
/// The startup assertion that needs a database, table ownership, proven by the real host refusing
/// to start rather than by a method throwing.
/// </summary>
[Collection(PlatformDatabaseSuite.Name)]
public sealed class PlatformStartupCheckTests(PlatformDatabaseFixture database)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_connected_role_assertion_rejects_the_owner_of_person()
    {
        await using var provider = PlatformDatabaseFixture.BuildProvider(
            database.SchemaOwnerConnectionString,
            ScopeTripwire.Disarmed);
        await using var services = provider.CreateAsyncScope();

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            PlatformStartupChecks.VerifyConnectedRoleAsync(
                services.ServiceProvider.Context(),
                Cancellation));

        Assert.Contains("owns platform.person", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_connected_role_assertion_accepts_the_application_role()
    {
        // The armed provider on purpose: the check reads current_user in a transaction of its own before
        // any role is assumed, and the tripwire has to recognise that as a scope.
        await using var services = database.ArmedScope();

        await PlatformStartupChecks.VerifyConnectedRoleAsync(
            services.ServiceProvider.Context(),
            Cancellation);
    }

    [Fact]
    public async Task The_host_refuses_to_start_connected_as_the_owner_of_person()
    {
        await using var host = HostConnectedTo(database.SchemaOwnerConnectionString);

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => host.StartAsync(Cancellation));

        Assert.Contains("owns platform.person", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_host_starts_when_connected_as_the_application_role()
    {
        await using var host = HostConnectedTo(database.ApplicationConnectionString);

        await host.StartAsync(Cancellation);
        await host.StopAsync(Cancellation);
    }

    /// <summary>
    /// Built from the host's own wiring extension: <c>WebApplicationFactory</c> configures after
    /// <c>Program.cs</c> has decided whether to wire persistence, so it would run with no database.
    /// </summary>
    private static WebApplication HostConnectedTo(string connectionString)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:Platform"] = connectionString,
            });

        builder.AddPlatformDatabase();

        return builder.Build();
    }
}
