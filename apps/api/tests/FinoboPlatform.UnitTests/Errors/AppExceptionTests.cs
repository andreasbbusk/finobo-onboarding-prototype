using FinoboPlatform.Core.Errors;
using Xunit;

namespace FinoboPlatform.UnitTests.Errors;

/// <summary>
/// The typed error hierarchy: the codes it can spell, the defaults it carries, and
/// what it refuses to put in front of a client.
/// </summary>
public sealed class AppExceptionTests
{
    private static readonly string[] Issues = ["issue"];

    [Fact]
    public void Maps_every_code_to_a_distinct_wire_value()
    {
        var codes = Enum.GetValues<ApiErrorCode>();
        var wireValues = codes.Select(code => code.WireValue()).ToList();

        Assert.Equal(codes.Length, wireValues.Distinct(StringComparer.Ordinal).Count());
        Assert.All(wireValues, value => Assert.Matches("^[a-z][a-z_]*$", value));
    }

    [Fact]
    public void Carries_the_unauthorized_default()
    {
        var error = new UnauthorizedException();

        Assert.Equal("Authentication required", error.Message);
        Assert.Equal(401, error.Status);
        Assert.Equal(ApiErrorCode.Unauthorized, error.Code);
    }

    [Fact]
    public void Carries_the_defaults_from_forbidden_through_bad_gateway()
    {
        Assert.Equal("Forbidden", new ForbiddenException().Message);
        Assert.Equal("Not found", new NotFoundException().Message);
        Assert.Equal("Conflict", new ConflictException().Message);
        Assert.Equal("Too many requests", new TooManyRequestsException().Message);
        Assert.Equal("Internal server error", new InternalErrorException().Message);
        Assert.Equal("Upstream service failed", new BadGatewayException().Message);
    }

    [Fact]
    public void Carries_the_in_progress_and_not_confirmed_defaults()
    {
        Assert.Equal("Already in progress", new InProgressException().Message);
        Assert.Equal("Upstream service did not confirm the request", new NotConfirmedException().Message);
    }

    [Fact]
    public void Leaves_details_absent_on_every_error_that_does_not_take_one()
    {
        AppException[] withoutDetails =
        [
            new ForbiddenException(),
            new NotFoundException(),
            new ConflictException(),
            new TooManyRequestsException(),
            new InternalErrorException(),
            new BadGatewayException(),
            new InProgressException(),
            new NotConfirmedException(),
            new ServiceUnavailableException("no details here"),
            new DailyLimitReachedException("no details here"),
            new BadRequestException("no details here"),
        ];

        Assert.All(withoutDetails, error => Assert.Null(error.Details));
    }

    [Fact]
    public void Leaves_the_401s_details_absent_wherever_no_caller_passes_one()
    {
        Assert.Null(new UnauthorizedException().Details);
        Assert.Null(new UnauthorizedException("refused").Details);
    }

    [Fact]
    public void Carries_details_on_the_three_errors_that_take_one()
    {
        var payload = new { challengeToken = "chal_1" };

        Assert.Same(payload, new BadRequestException("nope", payload).Details);
        Assert.Same(payload, new SchemaValidationException(payload).Details);
        Assert.Same(payload, new UnauthorizedException("nope", payload).Details);
    }

    [Fact]
    public void Keeps_the_cause_off_the_envelope_fields()
    {
        var cause = new InvalidOperationException("connection string rejected");
        var error = new InternalErrorException("Internal server error", cause);

        Assert.Same(cause, error.InnerException);
        Assert.Null(error.Details);
        Assert.DoesNotContain("connection string", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Maps_the_request_validation_failure_to_bad_request()
    {
        var error = BadRequestException.FromRequestValidation(Issues);

        Assert.Equal(ApiErrorCode.BadRequest, error.Code);
        Assert.Equal("Request validation failed", error.Message);
        Assert.NotNull(error.Details);
    }

    [Fact]
    public void Maps_a_schema_parse_failure_to_validation_error()
    {
        var error = new SchemaValidationException(Issues);

        Assert.Equal(ApiErrorCode.ValidationError, error.Code);
        Assert.Equal(400, error.Status);
    }
}
