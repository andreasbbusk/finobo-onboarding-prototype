namespace FinoboPlatform.HubSpotUpload.Writes;

/// <summary>What a contact keeps from its first touch, its attribution and its owner: an update never overwrites a value it holds.</summary>
internal static class FirstTouchProperties
{
    internal const string Ga = "ga";
    internal const string GaSession = "ga_session";
    internal const string Fbp = "fbp";
    internal const string Fbc = "fbc";
    internal const string GclAu = "gcl_au";
    internal const string Ttp = "ttp";
    internal const string LiFatId = "li_fat_id";
    internal const string NpPartnershipAttr = "np_partnership_attr";
    internal const string Gclid = "gclid";
    internal const string GclidC = "gclid__c";
    internal const string Fbclid = "fbclid";
    internal const string Ttclid = "ttclid";
    internal const string LandingPage = "landing_page";

    /// <summary>The HubSpot owner, which a booked meeting carries too.</summary>
    internal const string OwnerId = "hubspot_owner_id";

    /// <summary>All fourteen.</summary>
    internal static readonly IReadOnlyList<string> Names =
        [Ga, GaSession, Fbp, Fbc, GclAu, Ttp, LiFatId, NpPartnershipAttr, Gclid, GclidC, Fbclid, Ttclid, LandingPage, OwnerId];
}
