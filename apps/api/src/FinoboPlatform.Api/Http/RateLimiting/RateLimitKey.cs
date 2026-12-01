namespace FinoboPlatform.Api.Http.RateLimiting;

/// <summary>Who a rate limit counts requests for.</summary>
public enum RateLimitKey
{
    /// <summary>The resolved end-user IP, known before any credential is checked.</summary>
    ClientIp,

    /// <summary>The signed-in account, known only once authorization has established it.</summary>
    Account,

    /// <summary>The phone-verified proof's number, known only once authorization has established it.</summary>
    PhoneVerifiedProof,
}
