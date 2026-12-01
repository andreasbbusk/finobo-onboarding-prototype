namespace FinoboPlatform.Core.ServiceTokens;

/// <summary>
/// Which integration a service token authenticates, so one purpose's token cannot authenticate
/// another. Mirrors <c>service_token_purpose_chk</c>; <c>ServiceTokenPurposeTests</c> fails on drift.
/// </summary>
public enum ServiceTokenPurpose
{
    /// <summary>The HubSpot sync integration. Kept with no caller for a planned integration (N9).</summary>
    HubspotSync,
}
