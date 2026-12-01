using Azure.Core;
using FinoboPlatform.Infrastructure.Persistence;
using FinoboPlatform.Infrastructure.Persistence.Scopes;
using FinoboPlatform.UnitTests.Support.Doubles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FinoboPlatform.UnitTests.Persistence;

/// <summary>Which login the composition wires and who disposes the token data source; no case connects.</summary>
public sealed class PlatformPersistenceStartupTests
{
    private const string Passwordless = "Host=db;Database=platform;Username=id-dev-platform-api";

    private const string WithPassword = $"{Passwordless};Password=secret";

    // Port 1 refuses at once, so a data source left undisposed fails fast with a socket
    // error instead of the ObjectDisposedException the disposal test expects.
    private const string Unreachable = "Host=127.0.0.1;Port=1;Database=platform;Username=id-dev-platform-api";

    [Fact]
    public void A_passwordless_connection_string_and_a_credential_wire_a_token_data_source() =>
        Assert.True(WiresATokenDataSource(Passwordless, new ScriptedCredential("an-access-token")));

    [Fact]
    public void A_connection_string_that_carries_a_password_wires_none_even_with_a_credential() =>
        Assert.False(WiresATokenDataSource(WithPassword, new ScriptedCredential("an-access-token")));

    [Fact]
    public void A_host_that_supplies_no_credential_wires_none() =>
        Assert.False(WiresATokenDataSource(Passwordless, credential: null));

    [Fact]
    public async Task Disposing_the_provider_disposes_the_data_source_the_context_was_given()
    {
        var provider = new ServiceCollection()
            .AddPlatformPersistence(Unreachable, ScopeTripwire.Disarmed, new ScriptedCredential("an-access-token"))
            .BuildServiceProvider();

        // Only the context resolves the data source, as in the host. The scope outlives the
        // provider so the connection stays undisposed, and a refused open names the data source.
        await using var scope = provider.CreateAsyncScope();
        var connection = scope.ServiceProvider.GetRequiredService<PlatformDbContext>().Database.GetDbConnection();

        await provider.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(
            () => connection.OpenAsync(TestContext.Current.CancellationToken));
    }

    private static bool WiresATokenDataSource(string connectionString, TokenCredential? credential) =>
        new ServiceCollection()
            .AddPlatformPersistence(connectionString, ScopeTripwire.Disarmed, credential)
            .Any(descriptor => descriptor.ServiceType == typeof(NpgsqlDataSource));
}
