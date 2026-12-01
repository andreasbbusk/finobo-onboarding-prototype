using Azure;
using Azure.Identity;
using FinoboPlatform.Api;
using FinoboPlatform.Api.Database;
using FinoboPlatform.ContractTests.Support.Doubles;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace FinoboPlatform.ContractTests.Architecture;

/// <summary>Which login a connection string asks for, and a token failure failing the start.</summary>
public sealed class DatabaseAccessTokenTests
{
    private const string Passwordless =
        "Host=psql-dev-platform-finobo.postgres.database.azure.com;Database=platform;"
        + "Username=id-dev-platform-api;SSL Mode=Require";

    private const string WithPassword = "Host=db;Database=postgres;Username=finobo_app;Password=secret";

    public static TheoryData<Exception> CredentialFailures =>
    [
        new CredentialUnavailableException("No managed identity is available."),
        new AuthenticationFailedException("The identity is not authorised for this scope."),
        new RequestFailedException(500, "The identity endpoint is degraded."),
    ];

    [Theory]
    [MemberData(nameof(CredentialFailures))]
    public async Task A_credential_that_produces_no_token_fails_the_start_and_names_what_to_fix(
        Exception refusal)
    {
        var check = new AccessTokenStartupCheck(new FailingCredential(refusal));

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => check.StartAsync(TestContext.Current.CancellationToken));

        Assert.Contains("AZURE_CLIENT_ID", failure.Message, StringComparison.Ordinal);
        Assert.Same(refusal, failure.InnerException);
    }

    [Fact]
    public async Task An_identity_endpoint_that_never_answers_is_abandoned_inside_the_probe_budget()
    {
        var check = new AccessTokenStartupCheck(
            new HangingCredential(), budget: TimeSpan.FromMilliseconds(100));

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => check.StartAsync(TestContext.Current.CancellationToken));

        Assert.Contains("AZURE_CLIENT_ID", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_host_shutting_down_is_not_reported_as_a_credential_problem()
    {
        var check = new AccessTokenStartupCheck(new HangingCredential());
        using var shuttingDown = new CancellationTokenSource();

        await shuttingDown.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => check.StartAsync(shuttingDown.Token));
    }

    [Fact]
    public async Task A_credential_that_produces_a_token_lets_the_host_start()
    {
        var check = new AccessTokenStartupCheck(new StubCredential());

        await check.StartAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public void A_passwordless_connection_string_arms_the_token_check_before_the_connected_role_one()
    {
        var checks = StartupChecks(Passwordless);

        Assert.Equal(
            [typeof(AccessTokenStartupCheck), typeof(ConnectedRoleStartupCheck)],
            checks);
    }

    [Fact]
    public void A_connection_string_that_carries_a_password_arms_no_token_check() =>
        Assert.Equal([typeof(ConnectedRoleStartupCheck)], StartupChecks(WithPassword));

    [Fact]
    public void A_host_with_no_connection_string_arms_neither() =>
        Assert.Empty(StartupChecks(configured: null));

    private static List<Type> StartupChecks(string? configured)
    {
        var builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = PlatformEnvironments.Test });

        // Cleared so local appsettings or an exported connection string cannot decide the case.
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection(
            [KeyValuePair.Create("ConnectionStrings:Platform", configured)]);

        builder.AddPlatformDatabase();

        return builder.Services
            .Where(descriptor => descriptor.ServiceType == typeof(IHostedService))
            .Select(descriptor => descriptor.ImplementationType)
            .Where(IsADatabaseCheck)
            .Select(implementation => implementation!)
            .ToList();
    }

    private static bool IsADatabaseCheck(Type? implementation) =>
        implementation?.Namespace == typeof(ConnectedRoleStartupCheck).Namespace;
}
