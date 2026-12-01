namespace FinoboPlatform.Infrastructure.Meetings;

/// <summary>A Graph request cancelled while it waited for a slot in its mailbox's queue, so it was never sent.</summary>
internal sealed class MailboxWaitCanceledException(CancellationToken cancellationToken)
    : OperationCanceledException("The request was cancelled while it waited for a slot in its mailbox's queue, so it was never sent", cancellationToken);
