namespace FinoboPlatform.Api.Http.RateLimiting;

/// <summary>
/// Per-client limits for the public, abuse-prone and costly endpoints, opted into per route.
/// Constants rather than configuration: each number is a product decision with a cost on
/// one side and a lockout on the other. See
/// <c>docs/api/shared/rate-limiting.md</c>.
/// </summary>
public static class RateLimits
{
    /// <summary>The limit on <c>GET /address/search</c>.</summary>
    public static RateLimitPolicy AddressSearch { get; } = new("addressSearch", 60, TimeSpan.FromMinutes(1));

    /// <summary>The limit on <c>POST /address/enrich</c>.</summary>
    public static RateLimitPolicy AddressEnrich { get; } = new("addressEnrich", 15, TimeSpan.FromMinutes(1));

    // Each call stores a case and can queue a HubSpot write.
    /// <summary>The limit on <c>POST /onboarding/calculate</c>, per phone proof.</summary>
    public static RateLimitPolicy OnboardingCalculation { get; } =
        PerProof("onboardingCalculation", 10, TimeSpan.FromMinutes(15));

    // The email is the caller's to choose, so the proof is the only bound on the HubSpot writes it queues.
    /// <summary>The limit on <c>POST /onboarding/economic-check</c>, per phone proof.</summary>
    public static RateLimitPolicy EconomicCheck { get; } = PerProof("economicCheck", 10, TimeSpan.FromMinutes(15));

    /// <summary>The limit on <c>POST /otp/send</c>.</summary>
    public static RateLimitPolicy OtpSend { get; } = new("otpSend", 15, TimeSpan.FromMinutes(15));

    /// <summary>The limit on <c>POST /otp/verify</c>.</summary>
    public static RateLimitPolicy OtpVerify { get; } = new("otpVerify", 30, TimeSpan.FromMinutes(15));

    /// <summary>The limit on <c>POST /onboarding/lead</c>, the public write into the CRM before OTP.</summary>
    public static RateLimitPolicy SubmitLead { get; } = new("submitLead", 5, TimeSpan.FromMinutes(1));

    /// <summary>The limit on <c>GET /onboarding/banks</c>, where a request can refresh the list from HubSpot.</summary>
    public static RateLimitPolicy ListBanks { get; } = new("listBanks", 40, TimeSpan.FromMinutes(1));

    /// <summary>The limit on <c>POST /onboarding/fixed-expenses-estimate</c>.</summary>
    public static RateLimitPolicy EstimateFixedExpenses { get; } =
        new("estimateFixedExpenses", 40, TimeSpan.FromMinutes(1));

    /// <summary>The limit on <c>GET /meetings/slots</c>.</summary>
    public static RateLimitPolicy MeetingSlots { get; } = new("meetingSlots", 40, TimeSpan.FromMinutes(1));

    // The overlap guard is keyed on the email in the body, so only this bounds how many meetings one number books.
    /// <summary>The limit on <c>POST /meetings/book</c>, per phone proof.</summary>
    public static RateLimitPolicy BookMeeting { get; } = PerProof("bookMeeting", 5, TimeSpan.FromHours(1));

    /// <summary>Every policy. Registration walks this, so a new one is live once it is here.</summary>
    public static IReadOnlyList<RateLimitPolicy> All { get; } =
    [
        AddressSearch,
        AddressEnrich,
        OnboardingCalculation,
        EconomicCheck,
        OtpSend,
        OtpVerify,
        SubmitLead,
        ListBanks,
        EstimateFixedExpenses,
        MeetingSlots,
        BookMeeting,
    ];

    // A new number buys a new proof, so one IP is also held to ten people in the same flow.
    private static RateLimitPolicy PerProof(string name, int permitLimit, TimeSpan window) =>
        new(name, permitLimit, window, RateLimitKey.PhoneVerifiedProof, permitLimit * 10);
}
