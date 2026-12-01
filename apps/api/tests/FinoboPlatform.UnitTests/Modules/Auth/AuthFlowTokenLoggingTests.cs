using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Auth;

/// <summary>The continuation token finishes a flow, and the Sentry scrubber never sees log message text.</summary>
public sealed class AuthFlowTokenLoggingTests
{
    private const string Address = "kunde@finobo.dk";

    private const string Code = "12345678";

    private const string Replacement = "Nyt-Kodeord-1";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_registration_start_that_fails_logs_no_continuation_token()
    {
        var flow = new AuthFlow();
        flow.Registrar.RefusalToken = ScriptedIdentityRegistration.IssuedContinuationToken;
        flow.Registrar.FailingCall = "StartAsync";
        flow.Registrar.Failure = new IdentityFailure(503, "service_unavailable");

        await Assert.ThrowsAsync<BadGatewayException>(
            () => flow.Registrations.SignUpAsync(Contact(), Cancellation));

        AssertCarriesNoToken(flow.RegistrationLogger, ScriptedIdentityRegistration.IssuedContinuationToken);
    }

    [Fact]
    public async Task A_registration_confirm_that_fails_logs_no_continuation_token()
    {
        var flow = new AuthFlow();
        var flowId = await flow.Registrations.SignUpAsync(Contact(), Cancellation);
        flow.Registrar.RefusalToken = ScriptedIdentityRegistration.IssuedContinuationToken;
        flow.Registrar.FailingCall = "CompleteAsync";
        flow.Registrar.Failure = new IdentityFailure(503, "service_unavailable");

        await Assert.ThrowsAsync<BadGatewayException>(
            () => flow.Registrations.ConfirmAsync(flowId, Code, Cancellation));

        AssertCarriesNoToken(flow.RegistrationLogger, ScriptedIdentityRegistration.IssuedContinuationToken);
    }

    [Fact]
    public async Task A_reset_start_that_fails_logs_no_continuation_token()
    {
        var flow = new AuthFlow();
        flow.Resetter.RefusalToken = ScriptedIdentityPasswordReset.IssuedContinuationToken;
        flow.Resetter.FailingCall = "StartAsync";
        flow.Resetter.Failure = new IdentityFailure(503, "service_unavailable");

        await Assert.ThrowsAsync<BadGatewayException>(
            () => flow.Resets.StartAsync(Address, Cancellation));

        AssertCarriesNoToken(flow.ResetLogger, ScriptedIdentityPasswordReset.IssuedContinuationToken);
    }

    [Fact]
    public async Task A_reset_confirm_that_fails_logs_no_continuation_token()
    {
        var flow = new AuthFlow();
        var flowId = await flow.Resets.StartAsync(Address, Cancellation);
        flow.Resetter.RefusalToken = ScriptedIdentityPasswordReset.IssuedContinuationToken;
        flow.Resetter.FailingCall = "RedeemCodeAsync";
        flow.Resetter.Failure = new IdentityFailure(503, "service_unavailable");

        await Assert.ThrowsAsync<BadGatewayException>(
            () => flow.Resets.ConfirmAsync(flowId, Code, Replacement, Cancellation));

        AssertCarriesNoToken(flow.ResetLogger, ScriptedIdentityPasswordReset.IssuedContinuationToken);
    }

    /// <summary>Neither fields nor rendered text carry the token, and the recorder demonstrably recorded.</summary>
    private static void AssertCarriesNoToken(RecordingLogger logger, string token)
    {
        Assert.NotEmpty(logger.Entries);

        // Without a presence half, a run that logged nothing would pass as an absence.
        Assert.Contains(logger.Entries, entry => entry.Fields.ContainsKey("ProviderErrorCode"));
        Assert.Contains(logger.Entries, entry => entry.Message.Contains("503", StringComparison.Ordinal));

        Assert.All(logger.Entries, entry =>
        {
            Assert.DoesNotContain(token, entry.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(
                entry.Fields.Values,
                value => string.Equals(value?.ToString(), token, StringComparison.Ordinal));
        });
    }

    private static RegistrationContact Contact() => new(Address, "Ada", "Lovelace");
}
