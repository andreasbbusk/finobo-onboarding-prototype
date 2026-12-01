namespace FinoboPlatform.Core.Errors;

/// <summary>
/// The wire spelling of each <see cref="ApiErrorCode"/>. <c>CrossLanguageContractTests</c>
/// compares the whole set against the TypeScript one in both directions.
/// </summary>
public static class ApiErrorCodes
{
    /// <summary>The string a client branches on.</summary>
    public static string WireValue(this ApiErrorCode code) => code switch
    {
        ApiErrorCode.BadRequest => "bad_request",
        ApiErrorCode.Unauthorized => "unauthorized",
        ApiErrorCode.Forbidden => "forbidden",
        ApiErrorCode.NotFound => "not_found",
        ApiErrorCode.Conflict => "conflict",
        ApiErrorCode.TooManyRequests => "too_many_requests",
        ApiErrorCode.InternalError => "internal_error",
        ApiErrorCode.BadGateway => "bad_gateway",
        ApiErrorCode.ValidationError => "validation_error",
        ApiErrorCode.InProgress => "in_progress",
        ApiErrorCode.NotConfirmed => "not_confirmed",
        ApiErrorCode.ServiceUnavailable => "service_unavailable",
        ApiErrorCode.DailyLimitReached => "daily_limit_reached",
        _ => throw new ArgumentOutOfRangeException(nameof(code), code, "Unmapped API error code."),
    };
}
