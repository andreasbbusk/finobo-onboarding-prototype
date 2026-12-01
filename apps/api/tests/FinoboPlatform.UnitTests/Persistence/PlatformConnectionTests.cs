using FinoboPlatform.Infrastructure.Persistence.Connection;
using FinoboPlatform.UnitTests.Support.Doubles;
using Npgsql;
using Xunit;

namespace FinoboPlatform.UnitTests.Persistence;

/// <summary>
/// The two startup assertions on the connection string. Both settings are checked rather than
/// assigned, so an operator who sets <c>Multiplexing=true</c> learns that it does not apply.
/// </summary>
public sealed class PlatformConnectionTests
{
    private const string Configured = "Host=db;Database=postgres;Username=finobo_app";

    private const string WithPassword = $"{Configured};Password=secret";

    [Fact]
    public void Session_mode_applies_the_pool_bounds_the_server_ceiling_requires()
    {
        var effective = new NpgsqlConnectionStringBuilder(PlatformConnection.SessionMode(Configured));

        Assert.Equal(PlatformConnection.MaximumPoolSize, effective.MaxPoolSize);
        Assert.Equal(PlatformConnection.MinimumPoolSize, effective.MinPoolSize);
        Assert.False(effective.Multiplexing);
        Assert.False(effective.NoResetOnClose);
    }

    [Fact]
    public void Session_mode_refuses_a_multiplexed_connection_string()
    {
        var failure = Assert.Throws<InvalidOperationException>(
            () => PlatformConnection.SessionMode($"{Configured};Multiplexing=true"));

        Assert.Contains("Multiplexing", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Session_mode_refuses_a_connection_string_that_skips_the_pool_reset()
    {
        var failure = Assert.Throws<InvalidOperationException>(
            () => PlatformConnection.SessionMode($"{Configured};No Reset On Close=true"));

        Assert.Contains("No Reset On Close", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Configured, true)]
    [InlineData($"{Configured};Password=", true)]
    [InlineData(WithPassword, false)]
    public void A_login_needs_an_access_token_exactly_where_no_password_is_configured(
        string configured,
        bool needed) =>
        Assert.Equal(needed, PlatformConnection.NeedsAccessToken(configured));

    [Fact]
    public async Task A_token_data_source_carries_the_pool_bounds_and_still_no_password()
    {
        await using var dataSource = PlatformConnection.TokenAuthenticated(
            Configured, new ScriptedCredential("an-access-token"));

        var effective = new NpgsqlConnectionStringBuilder(dataSource.ConnectionString);

        Assert.Equal(PlatformConnection.MaximumPoolSize, effective.MaxPoolSize);
        Assert.Equal(PlatformConnection.MinimumPoolSize, effective.MinPoolSize);
        Assert.True(string.IsNullOrEmpty(effective.Password));
    }

    [Fact]
    public async Task A_token_data_source_verifies_the_server_whatever_the_string_configures()
    {
        await using var dataSource = PlatformConnection.TokenAuthenticated(
            $"{Configured};SSL Mode=Require", new ScriptedCredential("an-access-token"));

        var effective = new NpgsqlConnectionStringBuilder(dataSource.ConnectionString);

        Assert.Equal(SslMode.VerifyFull, effective.SslMode);
    }

    [Fact]
    public void A_password_login_keeps_the_ssl_mode_it_configures()
    {
        var effective = new NpgsqlConnectionStringBuilder(
            PlatformConnection.SessionMode($"{WithPassword};SSL Mode=Prefer"));

        Assert.Equal(SslMode.Prefer, effective.SslMode);
    }

    [Fact]
    public void A_token_data_source_is_no_way_around_the_two_pooling_assertions()
    {
        var failure = Assert.Throws<InvalidOperationException>(
            () => PlatformConnection.TokenAuthenticated(
                $"{Configured};Multiplexing=true", new ScriptedCredential("an-access-token")));

        Assert.Contains("Multiplexing", failure.Message, StringComparison.Ordinal);
    }
}
