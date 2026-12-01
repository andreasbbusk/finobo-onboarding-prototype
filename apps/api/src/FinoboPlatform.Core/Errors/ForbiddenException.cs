namespace FinoboPlatform.Core.Errors;

/// <summary>403.</summary>
public sealed class ForbiddenException(string message = ForbiddenException.DefaultMessage)
    : AppException(403, ApiErrorCode.Forbidden, message)
{
    /// <summary>The 403's text.</summary>
    public const string DefaultMessage = "Forbidden";
}
