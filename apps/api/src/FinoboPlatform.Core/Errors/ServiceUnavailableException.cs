namespace FinoboPlatform.Core.Errors;

/// <summary>503. What the request needs is not available yet, so the caller may try again later. Never sent to Sentry: report the cause before throwing it.</summary>
public sealed class ServiceUnavailableException(string message)
    : AppException(503, ApiErrorCode.ServiceUnavailable, message);
