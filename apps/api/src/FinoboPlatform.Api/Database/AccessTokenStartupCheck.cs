using Azure;
using Azure.Core;
using Azure.Identity;
using FinoboPlatform.Core;
using FinoboPlatform.Infrastructure.Persistence.Connection;

namespace FinoboPlatform.Api.Database;

/// <summary>Fails the startup probe, not every request, when no database token can be had.</summary>
/// <param name="budget">Defaults to well inside the startup probe's 62 seconds.</param>
internal sealed class AccessTokenStartupCheck(TokenCredential credential, TimeSpan? budget = null)
    : IHostedService
{
    /// <summary>Acquires one token before the host serves a request.</summary>
    /// <exception cref="InvalidOperationException">The credential produced no token.</exception>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        attempt.CancelAfter(budget ?? Timeouts.DatabaseTokenAtStartup);

        try
        {
            await EntraDatabaseToken.PasswordAsync(credential, attempt.Token);
        }
        catch (Exception failure) when (IsACredentialFailure(failure, cancellationToken))
        {
            throw new InvalidOperationException(
                "The platform connection string carries no password, so the database login is " +
                $"authenticated with an access token for {EntraDatabaseToken.Scope}, and none " +
                "could be acquired. AZURE_CLIENT_ID has to name the user-assigned identity the " +
                "container runs as, and that identity has to be the login the server matches.",
                failure);
        }
    }

    /// <summary>Nothing to stop; the check runs once.</summary>
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Everything except the host itself shutting down.</summary>
    private static bool IsACredentialFailure(Exception failure, CancellationToken host) =>
        failure switch
        {
            OperationCanceledException => !host.IsCancellationRequested,
            AuthenticationFailedException or RequestFailedException => true,
            _ => false,
        };
}
