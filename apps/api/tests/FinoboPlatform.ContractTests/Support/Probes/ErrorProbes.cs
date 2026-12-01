using FinoboPlatform.Core.Errors;

namespace FinoboPlatform.ContractTests.Support.Probes;

/// <summary>
/// The exceptions the probe endpoints throw, one per contract code. Throwing each
/// from a probe proves the middleware, not that any real endpoint reaches the code.
/// </summary>
internal static class ErrorProbes
{
    /// <summary>Message used wherever a probe needs one that is not a factory default.</summary>
    internal const string ProbeMessage = "probe failure";

    /// <summary>
    /// Every character class the default <c>System.Text.Json</c> encoder escapes and <c>JSON.stringify</c>
    /// does not, plus a quote, which both escape alike.
    /// </summary>
    internal const string AwkwardMessage = "Kunne ikke sende \"koden\" — prøv igen: 5 > 3 & it's late";

    /// <summary>
    /// The one detail payload a real endpoint returns: <c>POST /otp/verify</c> hands
    /// back a refreshed challenge token with a rejected code.
    /// </summary>
    internal static object Details { get; } = new { challengeToken = "chal_probe" };

    /// <summary>Issue list in the shape a schema failure produces.</summary>
    internal static object Issues { get; } = new[]
    {
        new { code = "invalid_string", path = new[] { "email" }, message = "Invalid email" },
    };

    /// <summary>The exception carrying a given contract code.</summary>
    internal static AppException ForCode(string wireCode) => wireCode switch
    {
        "bad_request" => new BadRequestException(ProbeMessage),
        "unauthorized" => new UnauthorizedException(),
        "forbidden" => new ForbiddenException(),
        "not_found" => new NotFoundException(),
        "conflict" => new ConflictException(),
        "too_many_requests" => new TooManyRequestsException(),
        "internal_error" => new InternalErrorException(),
        "bad_gateway" => new BadGatewayException(),
        "validation_error" => new SchemaValidationException(Issues),
        "in_progress" => new InProgressException(),
        "not_confirmed" => new NotConfirmedException(),
        "service_unavailable" => new ServiceUnavailableException(ProbeMessage),
        "daily_limit_reached" => new DailyLimitReachedException(ProbeMessage),
        _ => throw new ArgumentOutOfRangeException(nameof(wireCode), wireCode, "No probe for this code."),
    };
}
