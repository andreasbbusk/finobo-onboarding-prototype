namespace FinoboPlatform.Infrastructure.Sms;

/// <summary>
/// Renders a phone number for a log line. The last two digits are enough to recognise a
/// number you already have and not enough to be one.
/// </summary>
internal static class MaskedPhone
{
    private const int VisibleDigits = 2;

    /// <summary>Every character but the last two, replaced with an asterisk.</summary>
    internal static string Of(string phone)
    {
        ArgumentNullException.ThrowIfNull(phone);

        return phone.Length > VisibleDigits
            ? new string('*', phone.Length - VisibleDigits) + phone[^VisibleDigits..]
            : "**";
    }
}
