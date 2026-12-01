using FinoboPlatform.Core;
using FinoboPlatform.Core.Identity;
using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Core.Identity.Interfaces;
using FinoboPlatform.Core.Identity.Results;
using Microsoft.Graph;
using Microsoft.Graph.Models;
using Microsoft.Graph.Models.ODataErrors;

namespace FinoboPlatform.Infrastructure.Identity;

/// <summary>Account writes over app-only Graph. See <c>docs/api/shared/entra.md</c>.</summary>
internal sealed class EntraDirectoryClient(GraphServiceClient graph, string tenantDomain, TimeProvider clock)
    : IIdentityAdministration
{
    /// <summary>The sign-in type a local External ID account carries.</summary>
    private const string EmailSignInType = "emailAddress";

    private static readonly TimeSpan BetweenAttempts = TimeSpan.FromSeconds(2);

    /// <inheritdoc/>
    public Task<IdentityResult> RevokeSessionsAsync(Guid accountId, CancellationToken cancellationToken) =>
        AttemptAsync(
            () => graph.Users[accountId.ToString()].RevokeSignInSessions.PostAsRevokeSignInSessionsPostResponseAsync(
                cancellationToken: cancellationToken),
            cancellationToken);

    /// <inheritdoc/>
    public Task<IdentityResult> SetPasswordAsync(
        Guid accountId,
        string password,
        CancellationToken cancellationToken) =>
        AttemptAsync(
            () => graph.Users[accountId.ToString()].PatchAsync(
                new User
                {
                    PasswordProfile = new PasswordProfile
                    {
                        Password = password,
                        ForceChangePasswordNextSignIn = false,
                    },
                },
                cancellationToken: cancellationToken),
            cancellationToken);

    // Graph replaces the identities collection; the userPrincipalName identity survives the PATCH.
    /// <inheritdoc/>
    public Task<IdentityResult> SetEmailAsync(
        Guid accountId,
        string email,
        CancellationToken cancellationToken) =>
        AttemptAsync(
            () => graph.Users[accountId.ToString()].PatchAsync(
                new User
                {
                    Identities =
                    [
                        new ObjectIdentity
                        {
                            SignInType = EmailSignInType,
                            Issuer = tenantDomain,
                            IssuerAssignedId = email,
                        },
                    ],
                },
                cancellationToken: cancellationToken),
            cancellationToken);

    /// <inheritdoc/>
    public Task<IdentityResult> SetNameAsync(
        Guid accountId,
        AccountName name,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(name);

        return ConvergedAsync(
            () => AttemptAsync(
                () => graph.Users[accountId.ToString()].PatchAsync(
                    new User
                    {
                        GivenName = name.GivenName,
                        Surname = name.Surname,
                        DisplayName = name.DisplayName,
                    },
                    cancellationToken: cancellationToken),
                cancellationToken),
            cancellationToken);
    }

    /// <inheritdoc/>
    public Task<IdentityResult> DeleteAccountAsync(Guid accountId, CancellationToken cancellationToken) =>
        ConvergedAsync(() => DeleteOnceAsync(accountId, cancellationToken), cancellationToken);

    /// <inheritdoc/>
    public async Task<DirectoryLookup> FindAccountAsync(string email, CancellationToken cancellationToken)
    {
        var deadline = clock.GetUtcNow() + Timeouts.EntraAccountIndex;
        var found = await ReadAccountAsync(email, cancellationToken);

        // Only an answered read naming no account is worth waiting on; a refusal is final.
        while (found.AccountId is null && found.IsSuccess && clock.GetUtcNow() < deadline)
        {
            await Task.Delay(BetweenAttempts, clock, cancellationToken);

            found = await ReadAccountAsync(email, cancellationToken);
        }

        return found;
    }

    /// <summary>Repeats <paramref name="attempt"/> while it answers 404, up to the convergence window.</summary>
    private async Task<IdentityResult> ConvergedAsync(
        Func<Task<IdentityResult>> attempt,
        CancellationToken cancellationToken)
    {
        var deadline = clock.GetUtcNow() + Timeouts.EntraAccountConvergence;
        var answered = await attempt();

        // A 404 is the directory still converging on its own write; anything else is its answer.
        while (!answered.IsSuccess && answered.Failure.Status == 404 && clock.GetUtcNow() < deadline)
        {
            await Task.Delay(BetweenAttempts, clock, cancellationToken);

            answered = await attempt();
        }

        return answered;
    }

    /// <summary>One delete of the account.</summary>
    private Task<IdentityResult> DeleteOnceAsync(Guid accountId, CancellationToken cancellationToken) =>
        AttemptAsync(
            () => graph.Users[accountId.ToString()].DeleteAsync(cancellationToken: cancellationToken),
            cancellationToken);

    private async Task<DirectoryLookup> ReadAccountAsync(string email, CancellationToken cancellationToken)
    {
        Guid? found = null;

        var attempt = await AttemptAsync(
                async () => found = await IndexedAsync(email, cancellationToken),
                cancellationToken);

        return new(found, attempt.Failure);
    }

    // Both clauses and one advanced-query opt-in, or the answer is an empty page, not an error.
    /// <summary>One read of the directory's identity filter index.</summary>
    private async Task<Guid?> IndexedAsync(string email, CancellationToken cancellationToken)
    {
        var found = await graph.Users
            .GetAsync(
                request =>
                {
                    request.QueryParameters.Filter = GraphIdentityFilter.For(email, tenantDomain);
                    request.QueryParameters.Select = ["id"];
                    request.Headers.Add("ConsistencyLevel", "eventual");
                },
                cancellationToken);

        return found?.Value is [{ Id: { } id }, ..] ? Guid.Parse(id) : null;
    }

    private static async Task<IdentityResult> AttemptAsync(Func<Task> call, CancellationToken cancellationToken)
    {
        try
        {
            await call();

            return IdentityResult.Success;
        }
        catch (ODataError refused)
        {
            return new IdentityResult(new IdentityFailure(refused.ResponseStatusCode, refused.Error?.Code));
        }
        catch (HttpRequestException failure)
        {
            return Unreachable(failure);
        }
        catch (OperationCanceledException failure) when (!cancellationToken.IsCancellationRequested)
        {
            return Unreachable(failure);
        }
    }

    private static IdentityResult Unreachable(Exception failure) =>
        new(new IdentityFailure(null, null) { Cause = failure });
}
