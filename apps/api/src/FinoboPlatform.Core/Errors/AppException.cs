namespace FinoboPlatform.Core.Errors;

/// <summary>
/// The base of the typed error hierarchy: thrown by services and endpoints, mapped
/// centrally to the error envelope. See <c>docs/api/shared/errors.md</c>.
/// </summary>
public abstract class AppException : Exception
{
    /// <summary>Classifies a failure for the error envelope.</summary>
    /// <param name="message">Human-readable text. Never the contract.</param>
    /// <param name="details">Serialized into the envelope, so it may carry nothing the caller must not see.</param>
    /// <param name="innerException">Diagnostic cause. Reaches logs and Sentry, never the envelope.</param>
    protected AppException(
        int status,
        ApiErrorCode code,
        string message,
        object? details = null,
        Exception? innerException = null)
        : base(message, innerException)
    {
        Status = status;
        Code = code;
        Details = details;
    }

    /// <summary>HTTP status the envelope is returned with.</summary>
    public int Status { get; }

    /// <summary>The contract code a client branches on.</summary>
    public ApiErrorCode Code { get; }

    /// <summary>Structured payload, or <c>null</c> where the path deliberately drops it.</summary>
    public object? Details { get; }
}
