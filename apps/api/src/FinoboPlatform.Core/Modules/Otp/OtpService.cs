using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Auth.Proofs;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Otp.Interfaces;
using FinoboPlatform.Core.Sms;
using FinoboPlatform.Core.Sms.Interfaces;

namespace FinoboPlatform.Core.Modules.Otp;

/// <summary>
/// The pre-account OTP flow: send a code by SMS, and turn a correct one into proof of the number. No
/// database: the state is the caller's signed cookie and the <see cref="IOtpAttemptStore"/> counters.
/// </summary>
/// <param name="fixedCode">
/// The prototype's demo code, used for every send in place of a random one, since no SMS goes out.
/// Null draws a random code as Finobo's platform does.
/// </param>
public sealed class OtpService(
    IOtpAttemptStore attempts,
    IOtpChallengeCodec challenges,
    IPhoneVerifiedProofWriter proofs,
    ISmsClient sms,
    TimeProvider clock,
    string? fixedCode = null)
{
    /// <summary>Issues a code for <paramref name="phone"/> and sends it.</summary>
    /// <param name="phone">The number, already trimmed and validated by the request DTO.</param>
    /// <exception cref="TooManyRequestsException">The number's five-minute send quota is spent.</exception>
    /// <exception cref="DailyLimitReachedException">The number's daily send quota or daily guesses are spent.</exception>
    /// <exception cref="InternalErrorException">The provider did not accept the message.</exception>
    public async Task<OtpSent> SendAsync(string phone, CancellationToken cancellationToken)
    {
        var dailyWindowEnd = ChargeSend(phone);
        var code = fixedCode ?? OtpCode.Generate();

        // Signed before the message goes out: a codec that threw afterwards would leave
        // a code delivered to a caller who can never present it.
        var expiresAt = Expiry(OtpPolicy.Ttl);
        var challengeToken = challenges.Write(
            new OtpChallenge(phone, challenges.Digest(phone, expiresAt, code), expiresAt));

        var delivery = await sms
            .SendAsync(new SmsMessage(phone, Body(code)), cancellationToken);

        if (!delivery.Delivered)
        {
            // The day's charge goes back only when no message can have gone out, since an unknown outcome
            // may still deliver one; the five-minute charge always stays.
            if (CertainlyNotSent(delivery))
            {
                attempts.RefundSend(phone, OtpPolicy.DailyWindow, dailyWindowEnd);
            }

            // The adapter logs the reason and provider status, where the recipient is not in scope.
            throw new InternalErrorException(OtpMessages.SendFailed);
        }

        return new OtpSent(challengeToken, Seconds(OtpPolicy.Ttl));
    }

    /// <summary>
    /// Checks <paramref name="code"/> against the presented challenge and, on a match, mints the proof.
    /// Synchronous: it hashes against a cookie, so there is no I/O to await.
    /// </summary>
    /// <param name="challengeToken">The challenge cookie's value, or null when there was none.</param>
    /// <exception cref="BadRequestException">No live challenge or a wrong code, one message for both; a wrong code carries a refreshed challenge in <c>details</c>.</exception>
    /// <exception cref="TooManyRequestsException">The number's five-minute attempt lock has closed.</exception>
    /// <exception cref="DailyLimitReachedException">The number's daily attempt lock has closed.</exception>
    public OtpVerified Verify(string? challengeToken, string code)
    {
        var challenge = LiveChallenge(challengeToken)
            ?? throw new BadRequestException(OtpMessages.InvalidCode);

        var (attemptsInWindow, attemptsToday) = ChargeVerifyAttempt(challenge.Phone);
        var digest = challenges.Digest(challenge.Phone, challenge.ExpiresAt, code);

        // Ordinal comparison is fine here: the digest travels unencrypted in the caller's own cookie, so
        // timing reveals nothing the caller does not already hold.
        if (!string.Equals(digest, challenge.CodeHash, StringComparison.Ordinal))
        {
            throw Rejected(challenge, attemptsInWindow, attemptsToday);
        }

        attempts.ClearVerifyAttempts(challenge.Phone, OtpPolicy.Ttl);
        attempts.ClearVerifyAttempts(challenge.Phone, OtpPolicy.DailyWindow);

        return new OtpVerified(
            proofs.Write(new PhoneVerifiedProof(challenge.Phone, Expiry(OtpPolicy.PhoneVerifiedTtl))),
            Seconds(OtpPolicy.PhoneVerifiedTtl),
            challenge.Phone);
    }

    /// <summary>The challenge the caller presented, if it is genuine and still live.</summary>
    private OtpChallenge? LiveChallenge(string? token)
    {
        if (token is not { Length: > 0 })
        {
            return null;
        }

        var challenge = challenges.Read(token);

        return challenge is not null && challenge.ExpiresAt > clock.GetUtcNow() ? challenge : null;
    }

    // Charged before the compare, so each guess that reaches it rests on a count from one locked
    // increment and a burst of concurrent guesses cannot outrun the caps.
    /// <summary>Charges one attempt in each window and answers with the counts it reached.</summary>
    private (int AttemptsInWindow, int AttemptsToday) ChargeVerifyAttempt(string phone)
    {
        RequireGuessesLeftToday(phone);

        var attemptsInWindow = attempts.CountVerifyAttempt(phone, OtpPolicy.Ttl);

        if (attemptsInWindow > OtpPolicy.MaxVerifyAttempts)
        {
            throw new TooManyRequestsException(OtpMessages.TooManyAttempts);
        }

        // Charged only past the short check, so a guess refused there does not spend the day.
        var attemptsToday = attempts.CountVerifyAttempt(phone, OtpPolicy.DailyWindow);

        if (attemptsToday > OtpPolicy.MaxVerifyAttemptsPerDay)
        {
            throw new DailyLimitReachedException(OtpMessages.TooManyAttemptsPerDay);
        }

        return (attemptsInWindow, attemptsToday);
    }

    private void RequireGuessesLeftToday(string phone)
    {
        if (attempts.VerifyAttempts(phone, OtpPolicy.DailyWindow) >= OtpPolicy.MaxVerifyAttemptsPerDay)
        {
            throw new DailyLimitReachedException(OtpMessages.TooManyAttemptsPerDay);
        }
    }

    /// <summary>A wrong code's answer: a lock once it reached a cap, otherwise a 400 to retry with.</summary>
    private AppException Rejected(OtpChallenge challenge, int attemptsInWindow, int attemptsToday)
    {
        // The daily cap answers first: its message must not promise that a new code helps.
        if (attemptsToday >= OtpPolicy.MaxVerifyAttemptsPerDay)
        {
            return new DailyLimitReachedException(OtpMessages.TooManyAttemptsPerDay);
        }

        return attemptsInWindow >= OtpPolicy.MaxVerifyAttempts
            ? new TooManyRequestsException(OtpMessages.TooManyAttempts)
            : new BadRequestException(OtpMessages.InvalidCode, new OtpChallengeRefresh(challenges.Write(challenge)));
    }

    /// <summary>Charges one send in each window and answers with the end of the daily window it went into.</summary>
    private DateTimeOffset ChargeSend(string phone)
    {
        // Read before the short counter is charged, so taps after a spent day never get the five-minute answer.
        if (attempts.Sends(phone, OtpPolicy.DailyWindow) >= OtpPolicy.MaxSendsPerDay)
        {
            throw new DailyLimitReachedException(OtpMessages.TooManySendsPerDay);
        }

        // A code sent to a number whose guesses are spent could never be verified.
        RequireGuessesLeftToday(phone);

        if (attempts.CountSend(phone, OtpPolicy.Ttl).Count > OtpPolicy.MaxSendsPerWindow)
        {
            throw new TooManyRequestsException(OtpMessages.TooManySends);
        }

        // Charged only past the short check, so a resend tapped too early does not spend the day's quota.
        var sendsToday = attempts.CountSend(phone, OtpPolicy.DailyWindow);

        // Checked again because concurrent sends can all pass the read above; a refused one takes nothing,
        // or a concurrent send's refund would leave the day short.
        if (sendsToday.Count > OtpPolicy.MaxSendsPerDay)
        {
            attempts.RefundSend(phone, OtpPolicy.DailyWindow, sendsToday.WindowEnd);
            throw new DailyLimitReachedException(OtpMessages.TooManySendsPerDay);
        }

        return sendsToday.WindowEnd;
    }

    // A 5xx is left out: a failing gateway may still have passed the message on.
    /// <summary>Whether the provider refused the request outright, or none is configured, so no message went out.</summary>
    private static bool CertainlyNotSent(SmsDelivery delivery) =>
        delivery is { Reason: SmsFailureReasons.NotConfigured }
            or { Reason: SmsFailureReasons.HttpError, ProviderStatus: >= 400 and < 500 };

    private static string Body(string code) =>
        OtpMessages.CodeMessage(code, (int)OtpPolicy.Ttl.TotalMinutes);

    private static int Seconds(TimeSpan span) => (int)span.TotalSeconds;

    // Whole seconds: the payload's Unix `exp` drops a remainder, so a re-signed challenge would expire
    // fractionally early.
    private DateTimeOffset Expiry(TimeSpan ttl) =>
        DateTimeOffset.FromUnixTimeSeconds(clock.GetUtcNow().ToUnixTimeSeconds() + Seconds(ttl));
}
