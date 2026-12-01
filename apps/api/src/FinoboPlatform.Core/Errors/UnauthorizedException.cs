namespace FinoboPlatform.Core.Errors;

/// <summary>401.</summary>
/// <param name="details">Context the status and code cannot carry, such as which password still works.</param>
public sealed class UnauthorizedException(
    string message = UnauthorizedException.DefaultMessage,
    object? details = null)
    : AppException(401, ApiErrorCode.Unauthorized, message, details)
{
    /// <summary>The 401's text.</summary>
    public const string DefaultMessage = "Authentication required";
}
