using System.Text.RegularExpressions;

namespace FinoboPlatform.Core.Primitives;

/// <summary>A number the way a person reads it, as HubSpot's contacts hold it: <c>+45 12 34 56 78</c>.</summary>
public static partial class ContactPhone
{
    /// <summary>The spaced form of a canonical Danish E.164 number.</summary>
    public static string Spaced(string e164) => DanishE164().Replace(e164, "+45 $1 $2 $3 $4");

    [GeneratedRegex(@"^\+45(\d{2})(\d{2})(\d{2})(\d{2})$")]
    private static partial Regex DanishE164();
}
