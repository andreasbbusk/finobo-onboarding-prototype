using System.Text.Json.Serialization;

namespace FinoboPlatform.Core.Modules.Person;

/// <summary>The consent types Finobo records.</summary>
public enum ConsentType
{
    /// <summary>Marketing material.</summary>
    [JsonStringEnumMemberName(ConsentTypes.MarketingInformation)]
    MarketingInformation,

    /// <summary>Service communication about an existing engagement.</summary>
    [JsonStringEnumMemberName(ConsentTypes.CustomerServiceCommunication)]
    CustomerServiceCommunication,

    /// <summary>Direct one-to-one contact from an adviser.</summary>
    [JsonStringEnumMemberName(ConsentTypes.OneToOne)]
    OneToOne,
}
