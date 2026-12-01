namespace FinoboPlatform.Core.Errors;

/// <summary>
/// 429 for a cap counted over 24 hours. Distinct from <see cref="TooManyRequestsException"/>: the caller
/// cannot get past it by waiting a moment.
/// </summary>
public sealed class DailyLimitReachedException(string message)
    : AppException(429, ApiErrorCode.DailyLimitReached, message);
