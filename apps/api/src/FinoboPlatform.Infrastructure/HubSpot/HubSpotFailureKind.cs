namespace FinoboPlatform.Infrastructure.HubSpot;

/// <summary>Why a HubSpot call has no answer to hand back.</summary>
public enum HubSpotFailureKind
{
    /// <summary>No access token is configured, so nothing was sent.</summary>
    NotConfigured,

    /// <summary>No answer within the deadline.</summary>
    Timeout,

    /// <summary>The connection failed before HubSpot answered.</summary>
    Network,

    /// <summary>HubSpot answered with a non-2xx status.</summary>
    Http,

    /// <summary>A body that was not the JSON the call expects, or was larger than the download cap.</summary>
    InvalidBody,

    /// <summary>The access token belongs to a portal other than <c>HubSpot:PortalId</c>.</summary>
    PortalMismatch,

    /// <summary>The access token's portal could not be read, so no call is let through.</summary>
    PortalUnverified,
}
