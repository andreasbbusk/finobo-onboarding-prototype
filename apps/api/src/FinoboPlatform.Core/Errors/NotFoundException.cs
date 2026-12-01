namespace FinoboPlatform.Core.Errors;

/// <summary>404.</summary>
public sealed class NotFoundException(string message = NotFoundException.DefaultMessage)
    : AppException(404, ApiErrorCode.NotFound, message)
{
    /// <summary>The 404's text.</summary>
    public const string DefaultMessage = "Not found";
}
