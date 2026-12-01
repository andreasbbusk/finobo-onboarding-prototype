namespace FinoboPlatform.Core.Email;

/// <summary>One outgoing transactional email; neither the recipient nor the body may reach a log line.</summary>
/// <param name="To">Recipient address.</param>
/// <param name="Subject">The email subject.</param>
/// <param name="Html">The HTML body.</param>
/// <param name="IdempotencyKey">Stops a retried send duplicating; mint it from something stable, never a timestamp.</param>
public sealed record EmailMessage(EmailKind Kind, string To, string Subject, string Html, string IdempotencyKey);
