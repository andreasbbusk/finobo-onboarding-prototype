namespace FinoboPlatform.Core.Modules.Person;

/// <summary>
/// The wire spelling of each <see cref="ConsentType"/>, which is also the
/// <c>consent_event_consent_type_chk</c> value, and the order the API answers them in.
/// </summary>
public static class ConsentTypes
{
    /// <summary>Wire and database value for <see cref="ConsentType.MarketingInformation"/>.</summary>
    public const string MarketingInformation = "marketing_information";

    /// <summary>Wire and database value for <see cref="ConsentType.CustomerServiceCommunication"/>.</summary>
    public const string CustomerServiceCommunication = "customer_service_communication";

    /// <summary>Wire and database value for <see cref="ConsentType.OneToOne"/>.</summary>
    public const string OneToOne = "one_to_one";

    /// <summary>Every consent type, in the display order the consent list answers in.</summary>
    public static IReadOnlyList<ConsentType> All { get; } =
    [
        ConsentType.MarketingInformation,
        ConsentType.CustomerServiceCommunication,
        ConsentType.OneToOne,
    ];

    /// <summary>The string the wire and the database both use.</summary>
    public static string WireValue(this ConsentType type) => type switch
    {
        ConsentType.MarketingInformation => MarketingInformation,
        ConsentType.CustomerServiceCommunication => CustomerServiceCommunication,
        ConsentType.OneToOne => OneToOne,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unmapped consent type."),
    };

    /// <summary>The type <paramref name="wireValue"/> names.</summary>
    /// <returns><see langword="false"/> where it names none.</returns>
    // Tolerant: a stored type this build does not know reads as undecided rather than failing the
    // whole consent list.
    public static bool TryParse(string? wireValue, out ConsentType type)
    {
        switch (wireValue)
        {
            case MarketingInformation:
                type = ConsentType.MarketingInformation;
                return true;
            case CustomerServiceCommunication:
                type = ConsentType.CustomerServiceCommunication;
                return true;
            case OneToOne:
                type = ConsentType.OneToOne;
                return true;
            default:
                type = default;
                return false;
        }
    }

    /// <summary>
    /// The type a wire value names. For the route parameter, which <c>[AllowedValues]</c> has
    /// already narrowed, so an unknown value is a wiring mistake rather than a client one.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value names no consent type.</exception>
    public static ConsentType Parse(string wireValue) =>
        TryParse(wireValue, out var type)
            ? type
            : throw new ArgumentOutOfRangeException(nameof(wireValue), wireValue, "Unknown consent type.");
}
