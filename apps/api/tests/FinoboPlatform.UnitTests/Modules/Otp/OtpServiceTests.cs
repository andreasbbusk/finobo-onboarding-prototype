using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Otp;
using FinoboPlatform.Core.Modules.Otp.Interfaces;
using FinoboPlatform.Core.Sms;
using FinoboPlatform.Infrastructure.Otp;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Otp;

/// <summary>
/// The OTP flow one layer below HTTP: the SMS, the challenge, and where each rejection comes from,
/// none of which <c>OtpEndpointTests</c> can see.
/// </summary>
public sealed class OtpServiceTests
{
    private const string Phone = "+4522334455";

    private const string Code = "1234";

    private static readonly DateTimeOffset Now = new(2026, 8, 23, 12, 0, 0, TimeSpan.Zero);

    private static readonly TimeSpan Window = TimeSpan.FromMinutes(5);

    private static readonly TimeSpan Day = TimeSpan.FromHours(24);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Sends_one_message_to_the_number_it_was_given()
    {
        var flow = new OtpFlow();

        await flow.Service.SendAsync(Phone, Cancellation);

        Assert.Equal(Phone, Assert.Single(flow.Sms.Sent).To);
    }

    [Fact]
    public async Task Sends_the_danish_body_the_contract_specifies()
    {
        var flow = new OtpFlow();

        await flow.Service.SendAsync(Phone, Cancellation);

        var body = Assert.Single(flow.Sms.Sent).Body;
        Assert.Matches(@"^Din Finobo kode er \d{4}\. Den udløber om 5 minutter\.$", body);
    }

    [Fact]
    public async Task The_challenge_carries_the_digest_and_not_the_code()
    {
        var flow = new OtpFlow();

        var sent = await flow.Service.SendAsync(Phone, Cancellation);
        var code = flow.SentCode();

        var challenge = flow.Codec.Read(sent.ChallengeToken)!;
        Assert.Equal(flow.Codec.Digest(Phone, challenge.ExpiresAt, code), challenge.CodeHash);
        Assert.DoesNotContain(code, sent.ChallengeToken.Split('|'));
    }

    [Fact]
    public async Task The_challenge_expires_five_minutes_out()
    {
        var flow = new OtpFlow();

        var sent = await flow.Service.SendAsync(Phone, Cancellation);

        Assert.Equal(300, sent.ExpiresInSeconds);
        Assert.Equal(Now.AddMinutes(5), flow.Codec.Read(sent.ChallengeToken)!.ExpiresAt);
    }

    [Fact]
    public async Task A_fourth_code_inside_the_window_is_refused()
    {
        var flow = new OtpFlow();

        for (var attempt = 0; attempt < 3; attempt++)
        {
            await flow.Service.SendAsync(Phone, Cancellation);
        }

        var refusal = await Assert.ThrowsAsync<TooManyRequestsException>(
            () => flow.Service.SendAsync(Phone, Cancellation));

        Assert.Equal("too_many_requests", refusal.Code.WireValue());
        Assert.Equal(
            "Too many verification codes requested. Please wait before trying again.",
            refusal.Message);
    }

    [Fact]
    public async Task A_refused_send_reaches_no_provider()
    {
        var flow = new OtpFlow();

        for (var attempt = 0; attempt < 3; attempt++)
        {
            await flow.Service.SendAsync(Phone, Cancellation);
        }

        await Assert.ThrowsAsync<TooManyRequestsException>(() => flow.Service.SendAsync(Phone, Cancellation));

        Assert.Equal(3, flow.Sms.Sent.Count);
    }

    [Fact]
    public async Task The_send_quota_is_counted_per_number()
    {
        var flow = new OtpFlow();

        for (var attempt = 0; attempt < 3; attempt++)
        {
            await flow.Service.SendAsync(Phone, Cancellation);
        }

        var other = await flow.Service.SendAsync("+4533445566", Cancellation);

        Assert.NotEmpty(other.ChallengeToken);
    }

    [Fact]
    public async Task A_fifth_code_in_a_day_is_refused_even_in_a_fresh_window()
    {
        var flow = new OtpFlow();
        await flow.SpendTheDailySendsAsync();

        var refusal = await Assert.ThrowsAsync<DailyLimitReachedException>(
            () => flow.Service.SendAsync(Phone, Cancellation));

        Assert.Equal("daily_limit_reached", refusal.Code.WireValue());
        Assert.Equal(
            "Too many verification codes requested in the last 24 hours. Please try again later.",
            refusal.Message);
    }

    [Fact]
    public async Task Quick_taps_after_the_daily_cap_all_answer_daily_limit_reached()
    {
        var flow = new OtpFlow();
        await flow.SpendTheDailySendsAsync();

        for (var tap = 0; tap < 5; tap++)
        {
            var refusal = await Assert.ThrowsAnyAsync<AppException>(() => flow.Service.SendAsync(Phone, Cancellation));

            Assert.Equal("daily_limit_reached", refusal.Code.WireValue());
        }
    }

    [Fact]
    public async Task A_send_a_stale_daily_count_lets_through_is_refused_once_charged()
    {
        var flow = new OtpFlow(staleReads: true);
        await flow.SpendTheDailySendsAsync();

        await Assert.ThrowsAsync<DailyLimitReachedException>(() => flow.Service.SendAsync(Phone, Cancellation));

        Assert.Equal(4, flow.Sms.Sent.Count);
    }

    [Fact]
    public async Task A_send_refused_once_charged_gives_its_daily_charge_back()
    {
        var flow = new OtpFlow(staleReads: true);
        await flow.SpendTheDailySendsAsync();

        await Assert.ThrowsAsync<DailyLimitReachedException>(() => flow.Service.SendAsync(Phone, Cancellation));

        Assert.Equal(4, flow.Counters.Sends(Phone, Day));
    }

    [Fact]
    public async Task A_number_whose_guesses_for_the_day_are_spent_is_sent_no_code()
    {
        var flow = new OtpFlow();
        await flow.SpendTheDailyGuessesAsync();
        flow.Clock.Advance(Window);

        var refusal = await Assert.ThrowsAsync<DailyLimitReachedException>(
            () => flow.Service.SendAsync(Phone, Cancellation));

        Assert.Equal("Too many incorrect attempts in the last 24 hours. Please try again later.", refusal.Message);
        Assert.Equal(2, flow.Sms.Sent.Count);
    }

    [Theory]
    [InlineData(SmsFailureReasons.HttpError, 400)]
    [InlineData(SmsFailureReasons.NotConfigured, null)]
    public async Task A_delivery_the_provider_certainly_never_took_gives_the_days_send_back(string reason, int? status)
    {
        var flow = new OtpFlow(SmsDelivery.Failed(reason, status));

        for (var window = 0; window < 5; window++)
        {
            await Assert.ThrowsAsync<InternalErrorException>(() => flow.Service.SendAsync(Phone, Cancellation));
            flow.Clock.Advance(Window);
        }

        Assert.Equal(5, flow.Sms.Sent.Count);
    }

    [Theory]
    [InlineData(SmsFailureReasons.Timeout, null)]
    [InlineData(SmsFailureReasons.RequestFailed, null)]
    [InlineData(SmsFailureReasons.HttpError, 503)]
    public async Task A_delivery_that_may_have_gone_out_keeps_the_days_send(string reason, int? status)
    {
        var flow = new OtpFlow(SmsDelivery.Failed(reason, status));

        for (var window = 0; window < 4; window++)
        {
            await Assert.ThrowsAsync<InternalErrorException>(() => flow.Service.SendAsync(Phone, Cancellation));
            flow.Clock.Advance(Window);
        }

        await Assert.ThrowsAsync<DailyLimitReachedException>(() => flow.Service.SendAsync(Phone, Cancellation));
    }

    [Fact]
    public async Task A_failed_delivery_keeps_the_five_minute_charge()
    {
        var flow = new OtpFlow(SmsDelivery.Failed(SmsFailureReasons.HttpError, 400));

        for (var attempt = 0; attempt < 3; attempt++)
        {
            await Assert.ThrowsAsync<InternalErrorException>(() => flow.Service.SendAsync(Phone, Cancellation));
        }

        await Assert.ThrowsAsync<TooManyRequestsException>(() => flow.Service.SendAsync(Phone, Cancellation));
    }

    [Fact]
    public async Task A_code_refused_inside_the_window_costs_nothing_from_the_day()
    {
        var flow = new OtpFlow();

        for (var attempt = 0; attempt < 3; attempt++)
        {
            await flow.IssueAsync(Phone);
        }

        await Assert.ThrowsAsync<TooManyRequestsException>(() => flow.Service.SendAsync(Phone, Cancellation));
        flow.Clock.Advance(Window);

        Assert.NotEmpty(await flow.IssueAsync(Phone));
    }

    [Fact]
    public async Task A_provider_that_refuses_the_message_is_a_500()
    {
        var flow = new OtpFlow(SmsDelivery.Failed(SmsFailureReasons.HttpError, 400));

        var failure = await Assert.ThrowsAsync<InternalErrorException>(
            () => flow.Service.SendAsync(Phone, Cancellation));

        Assert.Equal("Failed to send verification code", failure.Message);
    }

    [Fact]
    public async Task A_failed_send_tells_the_caller_nothing_about_the_provider()
    {
        var flow = new OtpFlow(SmsDelivery.Failed(SmsFailureReasons.HttpError, 400));

        var failure = await Assert.ThrowsAsync<InternalErrorException>(
            () => flow.Service.SendAsync(Phone, Cancellation));

        Assert.Null(failure.Details);
        Assert.DoesNotContain("inmobile", failure.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_correct_code_answers_with_a_proof_for_the_challenged_number()
    {
        var flow = new OtpFlow();
        var challenge = await flow.IssueAsync(Phone);

        var phoneProof = flow.Service.Verify(challenge, flow.SentCode());

        Assert.Equal(3600, phoneProof.ExpiresInSeconds);
        Assert.Equal($"proof|{Phone}|{Now.AddHours(1).ToUnixTimeSeconds()}", phoneProof.PhoneVerifiedToken);
    }

    [Fact]
    public async Task The_proof_names_the_challenged_number_and_not_one_the_caller_supplied()
    {
        var flow = new OtpFlow();
        var challenge = await flow.IssueAsync(Phone);

        var phoneProof = flow.Service.Verify(challenge, flow.SentCode());

        Assert.Contains(Phone, phoneProof.PhoneVerifiedToken, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-token")]
    public void A_missing_or_unreadable_challenge_is_the_same_400_a_wrong_code_gets(string? token)
    {
        var flow = new OtpFlow();

        var refusal = Assert.Throws<BadRequestException>(() => flow.Service.Verify(token, Code));

        Assert.Equal("Invalid or expired verification code", refusal.Message);
    }

    [Fact]
    public void A_missing_challenge_carries_no_details() =>
        Assert.Null(Assert.Throws<BadRequestException>(
            () => new OtpFlow().Service.Verify(challengeToken: null, Code)).Details);

    [Fact]
    public async Task An_expired_challenge_is_refused()
    {
        var flow = new OtpFlow();
        var challenge = await flow.IssueAsync(Phone);
        var code = flow.SentCode();
        flow.Clock.Advance(TimeSpan.FromMinutes(5));

        Assert.Throws<BadRequestException>(() => flow.Service.Verify(challenge, code));
    }

    [Fact]
    public async Task A_challenge_one_second_short_of_expiry_still_verifies()
    {
        var flow = new OtpFlow();
        var challenge = await flow.IssueAsync(Phone);
        var code = flow.SentCode();
        flow.Clock.Advance(TimeSpan.FromMinutes(5) - TimeSpan.FromSeconds(1));

        Assert.NotEmpty(flow.Service.Verify(challenge, code).PhoneVerifiedToken);
    }

    [Fact]
    public async Task A_wrong_code_answers_400_with_a_refreshed_challenge()
    {
        var flow = new OtpFlow();
        var challenge = await flow.IssueAsync(Phone);

        var refusal = Assert.Throws<BadRequestException>(
            () => flow.Service.Verify(challenge, flow.WrongCode()));

        Assert.Equal("Invalid or expired verification code", refusal.Message);
        Assert.Equal(new OtpChallengeRefresh(challenge), refusal.Details);
    }

    [Fact]
    public async Task The_refreshed_challenge_does_not_extend_the_expiry()
    {
        var flow = new OtpFlow();
        var challenge = await flow.IssueAsync(Phone);
        flow.Clock.Advance(TimeSpan.FromMinutes(1));

        var refusal = Assert.Throws<BadRequestException>(
            () => flow.Service.Verify(challenge, flow.WrongCode()));

        Assert.Equal(challenge, ((OtpChallengeRefresh)refusal.Details!).ChallengeToken);
    }

    [Fact]
    public async Task The_fifth_wrong_code_answers_429()
    {
        var flow = new OtpFlow();
        var challenge = await flow.IssueAsync(Phone);

        for (var attempt = 0; attempt < 4; attempt++)
        {
            Assert.Throws<BadRequestException>(() => flow.Service.Verify(challenge, flow.WrongCode()));
        }

        var locked = Assert.Throws<TooManyRequestsException>(
            () => flow.Service.Verify(challenge, flow.WrongCode()));

        Assert.Equal("too_many_requests", locked.Code.WireValue());
        Assert.Equal("Too many incorrect attempts. Please request a new code.", locked.Message);
    }

    [Fact]
    public async Task A_locked_number_is_refused_even_with_the_right_code()
    {
        var flow = new OtpFlow();
        var challenge = await flow.IssueAsync(Phone);
        var code = flow.SentCode();

        for (var attempt = 0; attempt < 5; attempt++)
        {
            Assert.ThrowsAny<AppException>(() => flow.Service.Verify(challenge, flow.WrongCode()));
        }

        Assert.Throws<TooManyRequestsException>(() => flow.Service.Verify(challenge, code));
    }

    [Fact]
    public async Task A_guess_refused_inside_the_window_costs_nothing_from_the_day()
    {
        var flow = new OtpFlow();
        var challenge = await flow.GuessWrongAsync(5);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            Assert.Throws<TooManyRequestsException>(() => flow.Service.Verify(challenge, flow.WrongCode()));
        }

        flow.Clock.Advance(Window);
        var next = await flow.IssueAsync(Phone);

        Assert.Throws<BadRequestException>(() => flow.Service.Verify(next, flow.WrongCode()));
    }

    [Fact]
    public async Task The_tenth_wrong_guess_of_the_day_answers_daily_limit_reached_even_as_the_fifth_in_its_window()
    {
        var flow = new OtpFlow();
        await flow.GuessWrongAsync(5);
        flow.Clock.Advance(Window);
        var challenge = await flow.GuessWrongAsync(4);

        var locked = Assert.Throws<DailyLimitReachedException>(
            () => flow.Service.Verify(challenge, flow.WrongCode()));

        Assert.Equal("daily_limit_reached", locked.Code.WireValue());
    }

    [Fact]
    public async Task A_guess_after_the_tenth_inside_the_locked_window_answers_daily_limit_reached()
    {
        var flow = new OtpFlow();
        var challenge = await flow.SpendTheDailyGuessesAsync();

        var locked = Assert.ThrowsAny<AppException>(() => flow.Service.Verify(challenge, flow.SentCode()));

        Assert.Equal("daily_limit_reached", locked.Code.WireValue());
    }

    [Fact]
    public async Task The_eleventh_guess_in_a_day_is_refused_even_with_the_right_code_in_a_fresh_window()
    {
        var flow = new OtpFlow();
        await flow.GuessWrongAsync(5);
        flow.Clock.Advance(Window);
        await flow.GuessWrongAsync(4);
        flow.Clock.Advance(Window - TimeSpan.FromMinutes(1));

        // Sent while a guess remains: once the day's guesses are spent, no code is sent.
        var challenge = await flow.IssueAsync(Phone);
        flow.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Throws<DailyLimitReachedException>(() => flow.Service.Verify(challenge, flow.WrongCode()));

        var locked = Assert.Throws<DailyLimitReachedException>(
            () => flow.Service.Verify(challenge, flow.SentCode()));

        Assert.Equal("daily_limit_reached", locked.Code.WireValue());
        Assert.Equal("Too many incorrect attempts in the last 24 hours. Please try again later.", locked.Message);
    }

    [Fact]
    public async Task A_guess_a_stale_daily_count_lets_through_is_refused_before_the_compare()
    {
        var flow = new OtpFlow(staleReads: true);
        await flow.SpendTheDailyGuessesAsync();
        flow.Clock.Advance(Window);
        var challenge = await flow.IssueAsync(Phone);

        Assert.Throws<DailyLimitReachedException>(() => flow.Service.Verify(challenge, flow.SentCode()));
    }

    [Fact]
    public async Task The_daily_guess_cap_lifts_24_hours_after_the_first_wrong_guess()
    {
        var flow = new OtpFlow();
        await flow.SpendTheDailyGuessesAsync();
        flow.Clock.Advance(Day - Window);
        var challenge = await flow.IssueAsync(Phone);

        Assert.NotEmpty(flow.Service.Verify(challenge, flow.SentCode()).PhoneVerifiedToken);
    }

    [Fact]
    public async Task A_correct_code_clears_the_attempts_counted_against_the_number_in_both_windows()
    {
        var flow = new OtpFlow();
        var challenge = await flow.IssueAsync(Phone);
        var code = flow.SentCode();

        Assert.Throws<BadRequestException>(() => flow.Service.Verify(challenge, flow.WrongCode()));
        flow.Service.Verify(challenge, code);

        Assert.Equal(0, flow.Attempts.VerifyAttempts(Phone, Window));
        Assert.Equal(0, flow.Attempts.VerifyAttempts(Phone, Day));
    }

    [Fact]
    public async Task A_fixed_code_is_the_code_sent_and_the_code_that_proves_the_number()
    {
        var flow = new OtpFlow(fixedCode: "4321");

        var challenge = await flow.IssueAsync(Phone);

        Assert.Contains("4321", Assert.Single(flow.Sms.Sent).Body, StringComparison.Ordinal);
        Assert.Contains(Phone, flow.Service.Verify(challenge, "4321").PhoneVerifiedToken, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_fixed_code_is_the_same_on_every_send()
    {
        var flow = new OtpFlow(fixedCode: "4321");

        await flow.IssueAsync(Phone);
        await flow.IssueAsync(Phone);

        Assert.All(flow.Sms.Sent, message => Assert.Contains("4321", message.Body, StringComparison.Ordinal));
    }

    /// <summary>The service and its collaborators, wired the way the host wires them.</summary>
    private sealed class OtpFlow(SmsDelivery? delivery = null, bool staleReads = false, string? fixedCode = null)
    {
        /// <summary>The clock every expiry and quota window is measured against.</summary>
        internal MovableClock Clock { get; } = new(Now);

        /// <summary>Every message the service asked to have sent.</summary>
        internal ScriptedSmsClient Sms { get; } = new(delivery);

        /// <summary>Stands in for both proof writers and the challenge reader.</summary>
        internal ReversibleProofCodec Codec { get; } = new();

        /// <summary>The real quota counters, readable even when the service sees them through stale reads.</summary>
        internal InMemoryOtpAttemptStore Counters => field ??= new InMemoryOtpAttemptStore(Clock);

        /// <summary>The counters as the service sees them; stale reads leave only the checks after a charge.</summary>
        internal IOtpAttemptStore Attempts => field ??= staleReads ? new StaleReadOtpAttemptStore(Counters) : Counters;

        /// <summary>The service under test, built once per flow.</summary>
        internal OtpService Service =>
            field ??= new OtpService(Attempts, Codec, Codec, Sms, Clock, fixedCode);

        /// <summary>Sends a code and answers with the challenge it produced.</summary>
        internal async Task<string> IssueAsync(string phone) =>
            (await Service.SendAsync(phone, Cancellation)).ChallengeToken;

        /// <summary>Sends a code to <see cref="Phone"/>, spends <paramref name="guesses"/> wrong guesses on it, and answers with its challenge.</summary>
        internal async Task<string> GuessWrongAsync(int guesses)
        {
            var challenge = await IssueAsync(Phone);

            for (var guess = 0; guess < guesses; guess++)
            {
                Assert.ThrowsAny<AppException>(() => Service.Verify(challenge, WrongCode()));
            }

            return challenge;
        }

        /// <summary>Spends the number's daily guesses over two five-minute windows, and answers with the second window's challenge.</summary>
        internal async Task<string> SpendTheDailyGuessesAsync()
        {
            await GuessWrongAsync(5);
            Clock.Advance(Window);

            return await GuessWrongAsync(5);
        }

        /// <summary>Sends one code per five-minute window until the number's daily send cap is spent.</summary>
        internal async Task SpendTheDailySendsAsync()
        {
            for (var window = 0; window < 4; window++)
            {
                await IssueAsync(Phone);
                Clock.Advance(Window);
            }
        }

        /// <summary>The four digits in the message that actually went out.</summary>
        internal string SentCode() =>
            System.Text.RegularExpressions.Regex.Match(Sms.Sent[^1].Body, @"\d{4}").Value;

        /// <summary>A code that differs from the one that went out.</summary>
        internal string WrongCode() => SentCode() == "9999" ? "0000" : "9999";
    }
}
