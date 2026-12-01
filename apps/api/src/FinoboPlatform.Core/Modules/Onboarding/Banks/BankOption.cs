namespace FinoboPlatform.Core.Modules.Onboarding.Banks;

/// <summary>One bank a customer can pick.</summary>
/// <param name="Name">The label the customer sees.</param>
/// <param name="HubSpotValue">What a HubSpot write must send, since HubSpot refuses the label and the two can differ.</param>
public sealed record BankOption(string Name, string HubSpotValue)
{
    // Matched on the value because a label can be renamed in HubSpot.
    private const string OtherBankValue = "Anden bank";

    /// <summary>Whether this is HubSpot's option for a bank not listed.</summary>
    public bool IsOther => string.Equals(HubSpotValue, OtherBankValue, StringComparison.Ordinal);
}
