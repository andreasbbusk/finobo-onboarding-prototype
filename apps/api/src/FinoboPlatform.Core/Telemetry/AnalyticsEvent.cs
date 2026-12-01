namespace FinoboPlatform.Core.Telemetry;

/// <summary>
/// Product analytics event names. Each is a wire contract with an existing PostHog
/// dashboard, so a rename fails nothing; <c>CrossLanguageContractTests</c> pins the set.
/// </summary>
public static class AnalyticsEvent
{
    /// <summary>A visitor signed up.</summary>
    public const string AuthSignedUp = "auth_signed_up";

    /// <summary>A visitor logged in.</summary>
    public const string AuthLoggedIn = "auth_logged_in";

    /// <summary>The onboarding funnel's first lead submission.</summary>
    public const string OnboardingLeadSubmittedInitial = "onboarding_lead_submitted_initial";

    /// <summary>The onboarding funnel's full lead submission.</summary>
    public const string OnboardingLeadSubmittedFull = "onboarding_lead_submitted_full";

    /// <summary>An onboarding session produced an account.</summary>
    public const string OnboardingAccountCreated = "onboarding_account_created";

    /// <summary>A booking attempt booked a meeting.</summary>
    public const string CalculatorMeetingBooked = "calculator_meeting_booked";

    /// <summary>A booking attempt ended without a confirmed meeting.</summary>
    public const string CalculatorMeetingBookingFailed = "calculator_meeting_booking_failed";

    /// <summary>A pre-account caller accepted the economic check.</summary>
    public const string CalculatorEconomicCheckAccepted = "calculator_economic_check_accepted";

    /// <summary>A pre-account caller declined the economic check.</summary>
    public const string CalculatorEconomicCheckDeclined = "calculator_economic_check_declined";
}
