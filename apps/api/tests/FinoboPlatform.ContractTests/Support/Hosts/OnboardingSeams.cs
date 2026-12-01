using FinoboPlatform.ContractTests.Support.Doubles;
using FinoboPlatform.UnitTests.Support.Doubles;

namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>Everything an onboarding host scripts.</summary>
/// <param name="OnboardingRepository">What the case writes were asked to do.</param>
/// <param name="People">What person rows the calculation step created.</param>
/// <param name="Households">What household provisioning was asked for.</param>
/// <param name="Calculator">What the calculation asked the calculator for.</param>
/// <param name="Market">How often the calculation step's Director asked for the market.</param>
/// <param name="Analytics">What the funnel captured.</param>
/// <param name="Issues">What was reported to the operator but not to the caller.</param>
/// <param name="HubSpotUpload">What the lead and calculation endpoints handed the HubSpot upload.</param>
/// <param name="AddressProvider">What the calculation calls instead of Raadtilbolig on a cache miss.</param>
/// <param name="EnrichmentCache">What the calculation reads its property facts from instead of Postgres; empty unless a case fills it.</param>
/// <param name="Logs">What the host logged, at Information and above.</param>
/// <param name="Banks">What the bank list is read from and refreshed into instead of <c>platform.bank</c>.</param>
/// <param name="BankSource">What a refresh reads instead of HubSpot's bank property.</param>
internal sealed record OnboardingSeams(
    ScriptedOnboardingRepository OnboardingRepository,
    ScriptedPersonProvisioner People,
    ScriptedHouseholdRepository Households,
    RecordingCalculatorRunner Calculator,
    ScriptedMarketAssumptionsSource Market,
    RecordingAnalyticsClient Analytics,
    RecordingIssueReporter Issues,
    RecordingHubSpotUpload HubSpotUpload,
    ScriptedAddressProvider AddressProvider,
    ScriptedEnrichmentCache EnrichmentCache,
    CapturingLoggerProvider Logs,
    ScriptedBankRepository Banks,
    ScriptedBankSource BankSource);
