using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.UnitTests.Support.Doubles;
using Xunit;

namespace FinoboPlatform.UnitTests.Identity;

/// <summary>Which provider failures escalate and which return for the caller to map.</summary>
public sealed class IdentityFailureClassifierTests
{
    [Theory]
    [InlineData("no answer at all", null)]
    [InlineData("a zero status, which the transport uses for the same thing", 0)]
    [InlineData("a plain 500", 500)]
    [InlineData("a 502 from something in front of the tenant", 502)]
    [InlineData("a 503", 503)]
    [InlineData("a 504", 504)]
    public void An_outage_escalates_as_a_502(string _, int? status)
    {
        var logger = new RecordingLogger();

        Assert.Throws<BadGatewayException>(() =>
            IdentityFailureClassifier.ThrowUnlessClientError(
                logger,
                new IdentityFailure(status, null),
                IdentityOperation.SignIn));
    }

    [Fact]
    public void A_rate_limit_reaches_the_caller_as_a_429()
    {
        var logger = new RecordingLogger();

        Assert.Throws<TooManyRequestsException>(() =>
            IdentityFailureClassifier.ThrowUnlessClientError(
                logger,
                new IdentityFailure(429, null),
                IdentityOperation.Refresh));
    }

    [Theory]
    [InlineData("a refused credential", 400)]
    [InlineData("a rejected token", 401)]
    [InlineData("a forbidden write", 403)]
    [InlineData("an account the directory does not have", 404)]
    [InlineData("a conflict", 409)]
    [InlineData("a body the provider would not take", 422)]
    public void A_client_error_returns_for_the_caller_to_map(string _, int status)
    {
        var logger = new RecordingLogger();

        IdentityFailureClassifier.ThrowUnlessClientError(
            logger,
            new IdentityFailure(status, "whatever"),
            IdentityOperation.SetPassword);

        Assert.Empty(logger.Entries);
    }

    [Theory]
    [InlineData(503, "Identity provider request failed")]
    [InlineData(429, "Identity provider rate limit hit")]
    public void An_escalated_failure_logs_the_status_the_code_and_the_operation(int status, string message)
    {
        var logger = new RecordingLogger();

        Assert.ThrowsAny<AppException>(() =>
            IdentityFailureClassifier.ThrowUnlessClientError(
                logger,
                new IdentityFailure(status, "aadsts50000"),
                IdentityOperation.SetEmail));

        var line = Assert.Single(logger.Entries);
        Assert.StartsWith(message, line.Message, StringComparison.Ordinal);
        Assert.Equal("set-email", line.Fields["Operation"]);
        Assert.Equal(status, line.Fields["ProviderStatus"]);
        Assert.Equal("aadsts50000", line.Fields["ProviderErrorCode"]);
    }

    // The whole key set, so a fourth field (an address is in scope at every call site) cannot be added.
    [Theory]
    [InlineData(503)]
    [InlineData(429)]
    public void An_escalated_failure_logs_those_three_fields_and_no_others(int status)
    {
        var logger = new RecordingLogger();

        Assert.ThrowsAny<AppException>(() =>
            IdentityFailureClassifier.ThrowUnlessClientError(
                logger,
                new IdentityFailure(status, "aadsts50000"),
                IdentityOperation.SetEmail));

        // {OriginalFormat} is added by the logging infrastructure.
        Assert.Equal(
            ["Operation", "ProviderErrorCode", "ProviderStatus", "{OriginalFormat}"],
            Assert.Single(logger.Entries).Fields.Keys.Order(StringComparer.Ordinal));
    }

    // The operation name reaches the client verbatim, so its wire spelling is contract.
    [Theory]
    [InlineData(IdentityOperation.SignIn, "sign-in")]
    [InlineData(IdentityOperation.Refresh, "refresh")]
    [InlineData(IdentityOperation.RevokeSessions, "revoke-sessions")]
    [InlineData(IdentityOperation.SetPassword, "set-password")]
    [InlineData(IdentityOperation.SetEmail, "set-email")]
    public void The_502_names_the_operation_in_its_wire_spelling(IdentityOperation operation, string wire)
    {
        var refused = Assert.Throws<BadGatewayException>(() =>
            IdentityFailureClassifier.ThrowUnlessClientError(
                new RecordingLogger(),
                new IdentityFailure(500, null),
                operation));

        Assert.Equal($"Auth provider failed: {wire}", refused.Message);
    }

    [Fact]
    public void The_escalated_502_carries_the_failure_as_its_cause()
    {
        var transport = new HttpRequestException("the socket said no");

        var refused = Assert.Throws<BadGatewayException>(() =>
            IdentityFailureClassifier.ThrowUnlessClientError(
                new RecordingLogger(),
                new IdentityFailure(null, null) { Cause = transport },
                IdentityOperation.SignIn));

        var cause = Assert.IsType<IdentityFailureException>(refused.InnerException);
        Assert.Same(transport, cause.InnerException);
        Assert.Equal(IdentityOperation.SignIn, cause.Operation);
    }

    [Theory]
    [InlineData("no answer at all", null, false)]
    [InlineData("a 5xx", 500, false)]
    [InlineData("a rate limit", 429, false)]
    [InlineData("a refusal", 400, true)]
    public void The_client_error_test_agrees_with_what_escalates(string _, int? status, bool expected) =>
        Assert.Equal(expected, IdentityFailureClassifier.IsClientError(new IdentityFailure(status, null)));
}
