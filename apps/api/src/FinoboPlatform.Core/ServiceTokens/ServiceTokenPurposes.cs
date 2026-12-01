namespace FinoboPlatform.Core.ServiceTokens;

/// <summary>
/// The stored spelling of each <see cref="ServiceTokenPurpose"/>, and the way back. The
/// enum name is not the column's value, so <c>ToString</c> is never a substitute.
/// </summary>
public static class ServiceTokenPurposes
{
    /// <summary>Every purpose, which is also every value the constraint allows.</summary>
    public static IReadOnlyList<ServiceTokenPurpose> All { get; } = Enum.GetValues<ServiceTokenPurpose>();

    /// <summary>The value stored in <c>platform.service_token.purpose</c>.</summary>
    public static string WireValue(this ServiceTokenPurpose purpose) => purpose switch
    {
        ServiceTokenPurpose.HubspotSync => "hubspot_sync",
        _ => throw new ArgumentOutOfRangeException(nameof(purpose), purpose, "Unmapped service-token purpose."),
    };

    /// <summary>Reads a stored spelling back, for the CLI's <c>--purpose</c> flag.</summary>
    /// <returns><see langword="false"/> for anything outside the constraint.</returns>
    public static bool TryParse(string? wireValue, out ServiceTokenPurpose purpose)
    {
        foreach (var candidate in All)
        {
            if (string.Equals(candidate.WireValue(), wireValue, StringComparison.Ordinal))
            {
                purpose = candidate;

                return true;
            }
        }

        purpose = default;

        return false;
    }
}
