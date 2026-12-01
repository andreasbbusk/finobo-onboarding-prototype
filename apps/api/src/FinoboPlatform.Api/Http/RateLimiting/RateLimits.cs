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

    /// <summary>The limit on <c>POST /onboarding/create-account</c>, per phone proof.</summary>
    public static RateLimitPolicy CreateAccount { get; } = PerProof("createAccount", 10, TimeSpan.FromMinutes(15));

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

    /// <summary>The limit on <c>POST /auth/login</c>.</summary>
    public static RateLimitPolicy Login { get; } = new("login", 20, TimeSpan.FromMinutes(15));

    /// <summary>The limit on <c>POST /auth/signup</c>.</summary>
    public static RateLimitPolicy Signup { get; } = new("signup", 15, TimeSpan.FromMinutes(15));

    /// <summary>The limit on <c>POST /auth/forgot-password</c>.</summary>
    public static RateLimitPolicy ForgotPassword { get; } = new("forgotPassword", 5, TimeSpan.FromMinutes(15));

    /// <summary>The limit on <c>POST /auth/signup/confirm</c>.</summary>
    public static RateLimitPolicy ConfirmSignUp { get; } = new("confirmSignUp", 20, TimeSpan.FromMinutes(15));

    /// <summary>The limit on <c>POST /auth/forgot-password/confirm</c>.</summary>
    public static RateLimitPolicy ConfirmPasswordReset { get; } =
        new("confirmPasswordReset", 20, TimeSpan.FromMinutes(15));

    /// <summary>The limit on <c>POST /onboarding/confirm-account</c>, per phone proof.</summary>
    public static RateLimitPolicy ConfirmAccount { get; } = PerProof("confirmAccount", 20, TimeSpan.FromMinutes(15));

    /// <summary>The limit on <c>GET /household/invite</c> — the public landing lookup.</summary>
    public static RateLimitPolicy HouseholdInviteResolve { get; } = new("householdInviteResolve", 60, TimeSpan.FromMinutes(1));

    /// <summary>The limit on <c>POST /household/invite</c>, which mails any address the caller names.</summary>
    public static RateLimitPolicy HouseholdInviteSend { get; } = new("householdInviteSend", 5, TimeSpan.FromMinutes(15));

    /// <summary>The limit on <c>POST /auth/verify-email</c>.</summary>
    public static RateLimitPolicy VerifyEmail { get; } = new("verifyEmail", 5, TimeSpan.FromMinutes(15));

    /// <summary>The limit on <c>PATCH /auth/email</c>, per signed-in account.</summary>
    public static RateLimitPolicy UpdateEmail { get; } =
        new("updateEmail", 5, TimeSpan.FromMinutes(15), RateLimitKey.Account);

    /// <summary>The limit on <c>PATCH /auth/phone</c>.</summary>
    public static RateLimitPolicy UpdatePhone { get; } = new("updatePhone", 5, TimeSpan.FromMinutes(15));

    /// <summary>The limit on <c>POST /auth/email/confirm-current</c> and on <c>POST /auth/email/confirm</c>, counted per route and per signed-in account.</summary>
    public static RateLimitPolicy ConfirmEmailChange { get; } =
        new("confirmEmailChange", 20, TimeSpan.FromMinutes(15), RateLimitKey.Account);

    /// <summary>The limit on <c>POST /auth/phone/confirm</c>.</summary>
    public static RateLimitPolicy ConfirmPhoneChange { get; } =
        new("confirmPhoneChange", 20, TimeSpan.FromMinutes(15));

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

    // Each call can cost a Raadtilbolig rate request, so this caps one account at 20 of them a quarter hour.
    /// <summary>The limit on <c>POST /calculators/refinancing</c>, per signed-in account.</summary>
    public static RateLimitPolicy RefinancingCalculator { get; } =
        new("refinancingCalculator", 20, TimeSpan.FromMinutes(15), RateLimitKey.Account);

    /// <summary>Every policy. Registration walks this, so a new one is live once it is here.</summary>
    public static IReadOnlyList<RateLimitPolicy> All { get; } =
    [
        AddressSearch,
        AddressEnrich,
        CreateAccount,
        OnboardingCalculation,
        EconomicCheck,
        OtpSend,
        OtpVerify,
        Login,
        Signup,
        ForgotPassword,
        ConfirmSignUp,
        ConfirmPasswordReset,
        ConfirmAccount,
        HouseholdInviteResolve,
        HouseholdInviteSend,
        VerifyEmail,
        UpdateEmail,
        UpdatePhone,
        ConfirmEmailChange,
        ConfirmPhoneChange,
        SubmitLead,
        ListBanks,
        EstimateFixedExpenses,
        MeetingSlots,
        BookMeeting,
        RefinancingCalculator,
    ];

    // A new number buys a new proof, so one IP is also held to ten people in the same flow.
    private static RateLimitPolicy PerProof(string name, int permitLimit, TimeSpan window) =>
        new(name, permitLimit, window, RateLimitKey.PhoneVerifiedProof, permitLimit * 10);
}
