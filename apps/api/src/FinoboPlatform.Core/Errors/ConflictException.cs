namespace FinoboPlatform.Core.Errors;

/// <summary>409.</summary>
public sealed class ConflictException(string message = ConflictException.DefaultMessage)
    : AppException(409, ApiErrorCode.Conflict, message)
{
    /// <summary>The 409's text.</summary>
    public const string DefaultMessage = "Conflict";
}
