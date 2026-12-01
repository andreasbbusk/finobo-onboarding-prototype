namespace FinoboPlatform.Core.Errors;

/// <summary>
/// 504. An upstream provider was sent the request but never confirmed it, so its outcome is
/// unknown. A 5xx deliberately: a write that may have happened needs a human to look.
/// </summary>
public sealed class NotConfirmedException(
    string message = NotConfirmedException.DefaultMessage,
    Exception? innerException = null)
    : AppException(504, ApiErrorCode.NotConfirmed, message, details: null, innerException)
{
    /// <summary>The 504's text.</summary>
    public const string DefaultMessage = "Upstream service did not confirm the request";
}
