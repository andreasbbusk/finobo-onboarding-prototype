namespace FinoboPlatform.Core.Errors;

/// <summary>
/// 409 while an earlier request on the same subject, such as a booking for the same email, is still
/// running. Distinct from <see cref="ConflictException"/>: the caller waits and retries unchanged.
/// </summary>
public sealed class InProgressException(string message = InProgressException.DefaultMessage)
    : AppException(409, ApiErrorCode.InProgress, message)
{
    /// <summary>The in-progress 409's text.</summary>
    public const string DefaultMessage = "Already in progress";
}
