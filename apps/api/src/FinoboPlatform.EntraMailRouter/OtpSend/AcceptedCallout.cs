using FinoboPlatform.EntraMailRouter.OtpSend.Requests;

namespace FinoboPlatform.EntraMailRouter.OtpSend;

/// <summary>The parts of a callout the mail is built from, once every one is present.</summary>
// A class: a record's ToString would print every member, the address and code included.
internal sealed class AcceptedCallout
{
    private AcceptedCallout(string emailAddress, string code, string correlationId)
    {
        EmailAddress = emailAddress;
        Code = code;
        CorrelationId = correlationId;
    }

    /// <summary>The recipient's email address.</summary>
    internal string EmailAddress { get; }

    /// <summary>The one-time code.</summary>
    internal string Code { get; }

    /// <summary>The flow's correlation id, which a new code within the flow keeps.</summary>
    internal string CorrelationId { get; }

    /// <summary>The callout's email address, code and correlation id.</summary>
    /// <returns><see langword="null"/> when any of the three is missing or empty.</returns>
    internal static AcceptedCallout? From(OtpSendCalloutData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        return data is
        {
            OtpContext: { Identifier: { Length: > 0 } emailAddress, OneTimeCode: { Length: > 0 } code },
            AuthenticationContext.CorrelationId: { Length: > 0 } correlationId,
        }
            ? new AcceptedCallout(emailAddress, code, correlationId)
            : null;
    }
}
