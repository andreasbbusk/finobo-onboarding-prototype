using FinoboPlatform.Core.HubSpotUpload.Interfaces;
using FinoboPlatform.Core.Modules.Address;
using FinoboPlatform.Core.Modules.Calculators.Refinancing.Interfaces;
using FinoboPlatform.Core.Modules.Onboarding;
using FinoboPlatform.Core.Modules.Onboarding.Banks;
using FinoboPlatform.Core.Telemetry.Interfaces;
using FinoboPlatform.Infrastructure.Raadtilbolig;

namespace FinoboPlatform.Api.Modules.Onboarding;

/// <summary>The services <c>POST /onboarding/calculate</c> resolves, bound with <c>[AsParameters]</c>.</summary>
internal readonly record struct CalculateRefinancingServices(
    IRefinancingDirector Director,
    OnboardingCaseService Cases,
    BankListService Banks,
    AddressService AddressService,
    RaadtilboligOptions RaadtilboligOptions,
    IHubSpotUpload Upload,
    IIssueReporter Issues,
    ILoggerFactory LoggerFactory);
