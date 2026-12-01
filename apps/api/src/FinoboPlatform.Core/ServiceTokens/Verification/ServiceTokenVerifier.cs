using FinoboPlatform.Core.ServiceTokens.Interfaces;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Core.ServiceTokens.Verification;

/// <summary>Decides whether a bearer secret is an active service token. See <c>docs/api/shared/service-tokens.md</c>.</summary>
public sealed partial class ServiceTokenVerifier(
    IServiceTokenVerificationStore store,
    TimeProvider clock,
    ILogger<ServiceTokenVerifier> logger)
{
    /// <summary>Verifies a presented token against a purpose.</summary>
    /// <returns><see langword="false"/> for any failure to reach a decision, a command timeout included.</returns>
    /// <exception cref="OperationCanceledException">The caller withdrew the question, the one outcome that is not a refusal.</exception>
    public async Task<bool> VerifyAsync(
        ServiceTokenPurpose purpose,
        string presentedToken,
        CancellationToken cancellationToken)
    {
        var active = await FindActiveAsync(purpose, presentedToken, cancellationToken);
        if (active is null || HasExpired(active))
        {
            return false;
        }

        await StampLastUsedAsync(active.Id, cancellationToken);

        return true;
    }

    private async Task<ActiveServiceToken?> FindActiveAsync(
        ServiceTokenPurpose purpose,
        string presentedToken,
        CancellationToken cancellationToken)
    {
        try
        {
            return await store
                .FindActiveByHashAsync(purpose, ServiceTokenSecret.Hash(presentedToken), cancellationToken);
        }
        catch (Exception failure)
            when (failure is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // The line carries the purpose and the failure, and never the secret or its
            // hash: a hash in a log is still a credential once the plaintext leaks.
            LogLookupFailed(logger, purpose.WireValue(), failure);

            return null;
        }
    }

    // Awaited: a replica that stops (a deploy replaces it, and dev scales to zero) drops a
    // floating task, and an untrustworthy last_used_at invites revoking a token still in use.
    private async Task StampLastUsedAsync(Guid tokenId, CancellationToken cancellationToken)
    {
        try
        {
            await store.TouchLastUsedAsync(tokenId, cancellationToken);
        }
        catch (Exception failure)
            when (failure is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // A failed stamp only logs; the token was already verified.
            LogStampFailed(logger, tokenId, failure);
        }
    }

    private bool HasExpired(ActiveServiceToken active) =>
        active.ExpiresAt is { } expiry && expiry <= clock.GetUtcNow();

    [LoggerMessage(
        EventId = 8,
        Level = LogLevel.Error,
        Message = "service_token lookup failed {Purpose}")]
    private static partial void LogLookupFailed(ILogger logger, string purpose, Exception failure);

    [LoggerMessage(
        EventId = 9,
        Level = LogLevel.Warning,
        Message = "service_token last_used_at touch failed {TokenId}")]
    private static partial void LogStampFailed(ILogger logger, Guid tokenId, Exception failure);
}
