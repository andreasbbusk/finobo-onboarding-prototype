namespace FinoboPlatform.Core.Sms;

/// <summary>
/// One outgoing text message. Both members are personal data — the body carries the
/// verification code — so neither may reach a log line whole.
/// </summary>
/// <param name="To">Recipient, in the canonical E.164 form the contracts accept.</param>
public sealed record SmsMessage(string To, string Body);
