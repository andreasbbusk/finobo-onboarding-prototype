using FinoboPlatform.Core.Email;

namespace FinoboPlatform.EntraMailRouter.OtpSend;

/// <summary>The mail that carries a one-time code; one template for sign-up and reset alike.</summary>
internal static class OtpMail
{
    private const string TemplateName = "one-time-code";

    private const string IdempotencyPrefix = "entra-otp";

    /// <summary>The message for one accepted callout.</summary>
    internal static EmailMessage For(AcceptedCallout callout)
    {
        ArgumentNullException.ThrowIfNull(callout);

        var mail = EmailTemplate.Load(TemplateName).Render(new Dictionary<string, string>
        {
            ["code"] = callout.Code,
        });

        return new EmailMessage(EmailKind.Account, callout.EmailAddress, mail.Subject, mail.Html, IdempotencyKey(callout));
    }

    // The code is in the key because a new code within one flow keeps the flow's correlation id.
    private static string IdempotencyKey(AcceptedCallout callout) =>
        $"{IdempotencyPrefix}/{callout.CorrelationId}/{Sha256Hex.Of(callout.Code)}";
}
