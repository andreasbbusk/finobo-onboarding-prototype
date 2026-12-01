using FinoboPlatform.Infrastructure.Persistence.Connection;
using FinoboPlatform.UnitTests.Support.Doubles;
using Npgsql;
using Xunit;

namespace FinoboPlatform.UnitTests.Persistence;

/// <summary>The half of the token data source that needs no server.</summary>
public sealed class ManagedIdentityDataSourceTests
{
    private const string Server = "psql-dev-platform-finobo.postgres.database.azure.com";

    [Fact]
    public void The_login_is_the_principal_name_over_a_verified_channel_and_no_password()
    {
        var connection = new NpgsqlConnectionStringBuilder(
            ManagedIdentityDataSource.ConnectionString(Server, "platform", "id-dev-platform-api"));

        Assert.Equal(Server, connection.Host);
        Assert.Equal("platform", connection.Database);
        Assert.Equal("id-dev-platform-api", connection.Username);
        Assert.Equal(SslMode.VerifyFull, connection.SslMode);
        Assert.True(string.IsNullOrEmpty(connection.Password));
    }

    [Fact]
    public async Task A_refused_renewal_is_retried_on_the_failure_interval_not_the_refresh_one()
    {
        var credential = new RefusingCredential();

        await using var dataSource = ManagedIdentityDataSource.Create(
            "Host=db;Database=platform;Username=id-dev-platform-api",
            credential,
            refreshInterval: TimeSpan.FromMinutes(3),
            retryInterval: TimeSpan.FromMilliseconds(50));

        // The refresh interval alone could not produce three refusals before the deadline.
        await WaitForAsync(() => credential.Refusals >= 3);

        Assert.True(credential.Refusals >= 3, $"Refused {credential.Refusals} times.");
    }

    private static async Task WaitForAsync(Func<bool> satisfied)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);

        while (!satisfied() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }
    }
}
