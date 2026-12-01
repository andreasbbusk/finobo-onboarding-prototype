using FinoboPlatform.Core.Auth.PlusAddresses;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Auth;
using FinoboPlatform.Core.Modules.Onboarding;
using FinoboPlatform.Core.Modules.Onboarding.Registration;
using FinoboPlatform.Core.Telemetry;
using FinoboPlatform.UnitTests.Support.Doubles;

namespace FinoboPlatform.UnitTests.Modules.Onboarding;

/// <summary>The service under test with every seam it reaches, so a test names only its subject.</summary>
internal sealed class OnboardingFlow
{
    /// <summary>The number the proof cookie carried into the registration.</summary>
    internal const string Phone = "+4522334455";

    /// <summary>The address the registration is made with.</summary>
    internal const string Email = "ny.kunde@finobo.dk";

    /// <summary>The instant the clock the registration shares reports.</summary>
    internal static readonly DateTimeOffset Now = new(2026, 9, 10, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Builds the flow: the service and the registration collaborator it delegates to.</summary>
    /// <param name="distinctId">The browser's PostHog distinct id the request carried; none by default.</param>
    /// <param name="sessionId">The browser's PostHog session id the request carried; none by default.</param>
    internal OnboardingFlow(string? distinctId = null, string? sessionId = null)
    {
        Logger = new RecordingLogger<OnboardingService>();
        Registrations = new Registration(
            Flows,
            Registrar,
            Identity,
            People,
            Household,
            Addresses,
            new ScriptedInviteeRepository(),
            Analytics,
            Issues,
            new FixedClock(Now),
            new RecordingLogger<Registration>());
        Service = new OnboardingService(
            Registrations,
            People,
            Household,
            Addresses,
            new OnboardingCaseService(People, OnboardingRepository, Household, Calculator),
            OnboardingRepository,
            OnboardingRecallRepository,
            Calculator,
            Analytics,
            new RequestAnalyticsService(Analytics, distinctId, sessionId),
            Logger);
    }

    /// <summary>The subject.</summary>
    internal OnboardingService Service { get; }

    /// <summary>The registration flow the two account steps delegate to.</summary>
    internal Registration Registrations { get; }

    /// <summary>What the registration reached instead of the provider's sign-up flow.</summary>
    internal ScriptedIdentityRegistration Registrar { get; } = new();

    /// <summary>What the registration reached instead of the directory, for the rollback delete.</summary>
    internal ScriptedIdentityProvider Identity { get; } = new();

    /// <summary>The registration rows the flow was held in.</summary>
    internal ScriptedSignUpFlowRepository Flows { get; } = new();

    /// <summary>What the service asked for a person row.</summary>
    internal RecordingPersonProvisioner People { get; } = new();

    /// <summary>What signup asked the household module to provision or attach.</summary>
    internal ScriptedHouseholdService Household { get; } = new();
    /// <summary>The policy the contact's address is run through, in its strict mode.</summary>
    internal PlusAddressPolicy Addresses { get; } = new(PlusAddressMode.RefuseAll);

    /// <summary>What the four writes and the completion stamp were asked to do.</summary>
    internal ScriptedOnboardingRepository OnboardingRepository { get; } = new();

    /// <summary>What the recall read answered.</summary>
    internal ScriptedOnboardingRecallRepository OnboardingRecallRepository { get; } = new();

    /// <summary>What the registration asked the calculator for.</summary>
    internal RecordingCalculatorRunner Calculator { get; } = new();

    /// <summary>What the funnel captured.</summary>
    internal RecordingAnalyticsClient Analytics { get; } = new();

    /// <summary>What was reported to the operator but not to the caller.</summary>
    internal RecordingIssueReporter Issues { get; } = new();

    /// <summary>What the service logged.</summary>
    internal RecordingLogger<OnboardingService> Logger { get; }

    /// <summary>A complete registration: one goal, one loan, a contact and its consent.</summary>
    internal static AccountRegistration Registration(bool withGoals = true) =>
        new(
            Property,
            withGoals ? [new OnboardingGoal(GoalKind.Renovation, null)] : [],
            [Loan],
            new OnboardingContact(
                "Ada",
                "Lovelace",
                Email,
                Phone,
                [new OnboardingConsent("marketing_information", Granted: true)]));

    private static EnrichedProperty Property { get; } = new()
    {
        Address = "Njalsgade 21",
        ZipCode = 2300,
        City = "København S",
        PropertyType = "ejerlejlighed",
        SquareMeters = 74,
        EstimatedValue = 4_200_000,
        EstimatedValueSignal = PropertyValueSignals.PublicValuation,
        BbrNumber = null,
        RegisteredLoans = [],
    };

    private static OnboardingLoan Loan { get; } = new(
        Guid.Parse("9c1d7e40-2b83-4f56-8a09-6e4b1d0c3f77"),
        "realkredit",
        2_000_000,
        3.5m,
        25,
        "fast",
        "afdragsfrit",
        null,
        null,
        null,
        null);
}
