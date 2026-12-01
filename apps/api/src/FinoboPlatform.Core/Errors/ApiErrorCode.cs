namespace FinoboPlatform.Core.Errors;

/// <summary>
/// Every error code the API can emit. Adding one is a contract change that lands in
/// <c>@finobo/api-contracts</c> in the same PR.
/// </summary>
public enum ApiErrorCode
{
    /// <summary>400.</summary>
    BadRequest,

    /// <summary>401. No usable credentials.</summary>
    Unauthorized,

    /// <summary>403. Credentials that do not permit this.</summary>
    Forbidden,

    /// <summary>404.</summary>
    NotFound,

    /// <summary>409.</summary>
    Conflict,

    /// <summary>429.</summary>
    TooManyRequests,

    /// <summary>500. Opaque; the cause never reaches the client.</summary>
    InternalError,

    /// <summary>502. An upstream provider failed.</summary>
    BadGateway,

    /// <summary>400. A payload that did not satisfy its schema, away from request validation.</summary>
    ValidationError,

    /// <summary>409. An earlier request on the same subject is still running; retry unchanged later.</summary>
    InProgress,

    /// <summary>504. An upstream provider never confirmed the request, so its outcome is unknown.</summary>
    NotConfirmed,

    /// <summary>503. What the request needs is not available yet; the caller may try again later.</summary>
    ServiceUnavailable,

    /// <summary>429. A cap counted over 24 hours is spent, so a short wait does not lift it.</summary>
    DailyLimitReached,
}
