using System.Text.Json;
using FinoboPlatform.Api.Auth;
using FinoboPlatform.Api.Http.RateLimiting;
using FinoboPlatform.Api.Http.TrustedProxy;
using FinoboPlatform.Api.HubSpot;
using FinoboPlatform.Api.Modules.Onboarding.Requests;
using FinoboPlatform.Api.Modules.Onboarding.Responses;
using FinoboPlatform.Calculator.Refinancing;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.HubSpotUpload.Interfaces;
using FinoboPlatform.Core.Modules.Address;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Household;
using FinoboPlatform.Core.Modules.Onboarding;
using FinoboPlatform.Core.Modules.Onboarding.Banks;
using FinoboPlatform.Core.Telemetry;
using Microsoft.AspNetCore.Http.HttpResults;

namespace FinoboPlatform.Api.Modules.Onboarding;

/// <summary>The onboarding module's endpoints. See <c>docs/api/modules/onboarding.md</c>.</summary>
internal static partial class OnboardingEndpoints
{
    /// <summary>The issue raised when a calculation drops its bank because the stored list could not be read.</summary>
    internal const string BankListUnreadableIssue = "Calculation went on without its bank: the bank list could not be read";

    // Warning 80's Reason values, which a Sentry dashboard groups by, so each stays one of a fixed few.
    private static class FactsReason
    {
        /// <summary>No slug was picked, or one enrich refuses.</summary>
        internal const string NoAddress = "no_address";

        /// <summary>Raadtilbolig has no property at the address.</summary>
        internal const string NotInRaadtilbolig = "not_in_raadtilbolig";

        /// <summary>Raadtilbolig could not tie the address to one property.</summary>
        internal const string Unresolved = "unresolved";

        /// <summary>The lookup failed inside the provider.</summary>
        internal const string RaadtilboligFailed = "raadtilbolig_failed";

        /// <summary>The endpoint's own deadline ended the lookup.</summary>
        internal const string Timeout = "timeout";

        /// <summary>The property was found without a public valuation above 0.</summary>
        internal const string MissingValuation = "missing_valuation";
    }

    // Warning 80's PropertyType values beside Raadtilbolig's own types, for the same dashboard.
    private static class FactsPropertyType
    {
        /// <summary>No type this build knows.</summary>
        internal const string Unknown = "unknown";

        /// <summary>Candidates of more than one known type.</summary>
        internal const string Mixed = "mixed";
    }

    /// <summary>
    /// Maps the initial lead, the bank list, the fixed expenses estimate, the calculation, the registration pair, the
    /// stored result and the economic-check answer.
    /// </summary>
    internal static void MapOnboardingEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        var onboarding = app.MapGroup(OnboardingRoutes.Onboarding).WithTags(OnboardingRoutes.Tag);

        // No proof: the contact step runs before the number is proved, so the rate limit is the only bound.
        onboarding.MapPost(OnboardingRoutes.Lead, SubmitLeadAsync)
            .WithName(OnboardingRoutes.SubmitLeadOperation)
            .RequireRateLimiting(RateLimits.SubmitLead.Name);

        // No proof: the bank step comes before the phone check, and the list holds no personal data.
        onboarding.MapGet(OnboardingRoutes.Banks, ListBanksAsync)
            .WithName(OnboardingRoutes.ListBanksOperation)
            .RequireRateLimiting(RateLimits.ListBanks.Name);

        // No proof: the expenses step comes before the phone check, so the rate limit is the only bound.
        onboarding.MapPost(OnboardingRoutes.FixedExpensesEstimate, EstimateFixedExpenses)
            .WithName(OnboardingRoutes.EstimateFixedExpensesOperation)
            .RequireRateLimiting(RateLimits.EstimateFixedExpenses.Name);

        onboarding.MapPost(OnboardingRoutes.Calculate, CalculateRefinancingAsync)
            .WithName(OnboardingRoutes.CalculateRefinancingOperation)
            .RequireRateLimiting(RateLimits.OnboardingCalculation.Name)
            .RequirePhoneVerifiedProof();

        onboarding.MapPost(OnboardingRoutes.CreateAccount, CreateAccountAsync)
            .WithName(OnboardingRoutes.CreateAccountOperation)
            .RequireRateLimiting(RateLimits.CreateAccount.Name)
            .RequirePhoneVerifiedProof();

        // Still no session; the proof's number was already matched to the case at create-account.
        onboarding.MapPost(OnboardingRoutes.ConfirmAccount, ConfirmAccountAsync)
            .WithName(OnboardingRoutes.ConfirmAccountOperation)
            .RequireRateLimiting(RateLimits.ConfirmAccount.Name)
            .RequirePhoneVerifiedProof();

        onboarding.MapGet(OnboardingRoutes.Result, GetResultAsync)
            .WithName(OnboardingRoutes.GetResultOperation)
            .RequireAuth();

        onboarding.MapPost(OnboardingRoutes.EconomicCheck, AcceptEconomicCheckAsync)
            .WithName(OnboardingRoutes.AcceptEconomicCheckOperation)
            .RequireRateLimiting(RateLimits.EconomicCheck.Name)
            .RequirePhoneVerifiedProof();
    }

    private static async Task<NoContent> SubmitLeadAsync(
        SubmitLeadRequest body,
        HttpContext context,
        ClientIpResolver clientIps,
        IHubSpotUpload upload,
        RequestAnalyticsService analytics,
        ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(clientIps);
        ArgumentNullException.ThrowIfNull(upload);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        await MarketingConsentGate.WriteAsync(
            body.Contact.Consents,
            loggerFactory,
            () => upload.SubmitLeadAsync(body.ToLeadSubmission(clientIps.Resolve(context))));

        // Outside the gate: the web sends the lead only with marketing consent, and the event's own
        // gate is statistics consent, which decides whether the PostHog id header arrives (D193).
        InitialLeadEvent.Capture(analytics, body.ToInitialLead());

        return TypedResults.NoContent();
    }

    private static async Task<Ok<ListBanksResponse>> ListBanksAsync(
        BankListService banks,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(banks);

        var listed = await banks.ListAsync(cancellationToken);

        return TypedResults.Ok(new ListBanksResponse(
            [.. listed.Banks.Select(bank => new BankResponse(bank.Name))],
            listed.Other is { } other ? new BankResponse(other.Name) : null));
    }

    private static Ok<EstimateFixedExpensesResponse> EstimateFixedExpenses(EstimateFixedExpensesRequest body)
    {
        ArgumentNullException.ThrowIfNull(body);

        return TypedResults.Ok(new EstimateFixedExpensesResponse(FixedExpensesEstimate.Of(
            body.Household.Adults,
            body.Household.Children,
            SalaryOf(body.Income?.FirstAdultGrossMonthlySalary),
            SalaryOf(body.Income?.SecondAdultGrossMonthlySalary))));
    }

    // Calculated once, queued for HubSpot, then stored, so a failed store still leaves the write queued. The proof's
    // expiry bounds how long the stored case can be claimed.
    private static async Task<Ok<CalculateRefinancingResponse>> CalculateRefinancingAsync(
        CalculateRefinancingRequest body,
        IPhoneVerifiedProofContext proof,
        [AsParameters] CalculateRefinancingServices services,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(proof);

        var calculation = (await services.Director.CalculateAsync(body.ToRequest(), cancellationToken)).RequireCalculated();
        var economy = await EconomyAsync(body, services, cancellationToken);

        await MarketingConsentGate.WriteAsync(
            body.Consents,
            services.LoggerFactory,
            () => RecordCalculationAsync(body, calculation.Result, economy, services));

        var storedCase = await services.Cases.StoreAsync(
            body.ToCase(calculation.Result),
            body.Household.Adults,
            body.Household.Children,
            economy,
            calculation,
            proof.Proof.ExpiresAt,
            cancellationToken);

        return TypedResults.Ok(CalculateRefinancingResponse.From(storedCase, [.. body.Goals.Select(goal => goal.ToGoal().Kind)]));
    }

    private static async Task<HouseholdEconomy> EconomyAsync(
        CalculateRefinancingRequest body,
        CalculateRefinancingServices services,
        CancellationToken cancellationToken) =>
        new(
            body.Bank is { } name ? await CurrentBankAsync(name, services, cancellationToken) : null,
            body.FixedMonthlyExpenses,
            SalaryOf(body.Income?.FirstAdultGrossMonthlySalary),
            SalaryOf(body.Income?.SecondAdultGrossMonthlySalary));

    private static MonthlySalary? SalaryOf(decimal? grossMonthly) =>
        grossMonthly is { } kroner ? MonthlySalary.FromGross(kroner) : null;

    // A bank never stops the calculation, so one the stored list cannot confirm is dropped. No refresh here, because
    // the name came from GET /onboarding/banks, which refreshes.
    private static async Task<string?> CurrentBankAsync(
        string name,
        CalculateRefinancingServices services,
        CancellationToken cancellationToken)
    {
        var logger = services.LoggerFactory.CreateLogger(typeof(OnboardingEndpoints));

        var bank = await UnreadableBankList.OrNullAsync(
            async () =>
            {
                var listed = await services.Banks.FindAsync(name, cancellationToken);

                if (listed is null)
                {
                    LogBankDropped(logger, "not_listed");
                }

                return listed;
            },
            BankListUnreadableIssue,
            services.Issues,
            logger);

        return bank?.HubSpotValue;
    }

    /// <summary>Queues the calculation for HubSpot with whatever property facts the provider can give.</summary>
    private static async Task RecordCalculationAsync(
        CalculateRefinancingRequest body,
        RefinancingResult result,
        HouseholdEconomy economy,
        CalculateRefinancingServices services)
    {
        var logger = services.LoggerFactory.CreateLogger(typeof(OnboardingEndpoints));
        var facts = await PropertyFactsAsync(
            services.AddressService, body.Property.EnrichmentSlug(), services.RaadtilboligOptions.TotalTimeout, logger);

        await services.Upload.RecordCalculationAsync(body.ToCalculationSubmission(result, facts, economy));
    }

    // The slug is the caller's, so it is used only as the key enrich takes from anyone. Facts the provider cannot
    // give are left out rather than fail the calculation or the write's other properties.
    private static async Task<PropertyFacts?> PropertyFactsAsync(
        AddressService addressService,
        string? slug,
        TimeSpan lookupTimeout,
        ILogger logger)
    {
        if (slug is null)
        {
            LogFactsIncomplete(logger, FactsReason.NoAddress, FactsPropertyType.Unknown);
            return null;
        }

        // Not the request's token: an aborted request must not lose the write its finished calculation queues.
        using var deadline = new CancellationTokenSource(lookupTimeout);

        try
        {
            // No label: the facts need the provider, and an address-only property carries none.
            var enrichment = await addressService.EnrichAsync(slug, displayLabel: null, deadline.Token);
            if (ShortfallOf(enrichment) is { } shortfall)
            {
                LogFactsIncomplete(logger, shortfall.Reason, shortfall.PropertyType);
            }

            return enrichment.Property.Facts;
        }
        catch (AppException failure)
        {
            LogFactsIncomplete(logger, ReasonOf(failure), FactsPropertyType.Unknown);
            return null;
        }
        catch (OperationCanceledException)
        {
            LogFactsIncomplete(logger, FactsReason.Timeout, FactsPropertyType.Unknown);
            return null;
        }
    }

    // A valuation counts only when positive, the rule the HubSpot upload sends it by.
    private static (string Reason, string PropertyType)? ShortfallOf(PropertyEnrichment enrichment) =>
        enrichment switch
        {
            { ProviderFailed: true } => (FactsReason.RaadtilboligFailed, FactsPropertyType.Unknown),
            { Miss: { } miss } => (
                miss.IsUnresolved ? FactsReason.Unresolved : FactsReason.NotInRaadtilbolig,
                CandidateTypeOf(miss.CandidateTypes)),
            { Property.Facts.PublicValuation: > 0m } => null,
            _ => (FactsReason.MissingValuation, StoredPropertyTypeOf(enrichment.Property) ?? FactsPropertyType.Unknown),
        };

    // A blank or malformed slug names no pick, and a pick that reads as no address keeps the lookup's own cause.
    private static string ReasonOf(AppException failure) =>
        failure switch
        {
            BadRequestException => FactsReason.NoAddress,
            NotFoundException => FactsReason.NotInRaadtilbolig,
            _ => FactsReason.RaadtilboligFailed,
        };

    // The mapper's provenance, which the cache keeps, so a cached property still has its type.
    private static string? StoredPropertyTypeOf(EnrichedProperty property) =>
        property.EnrichmentData?.GetValueOrDefault(EnrichedProperty.EnrichmentDataPropertyTypeKey) is
        { ValueKind: JsonValueKind.String } type
            ? type.GetString()
            : null;

    private static string CandidateTypeOf(IReadOnlyList<string> knownTypes) =>
        knownTypes.Distinct(StringComparer.Ordinal).ToList() switch
        {
            [] => FactsPropertyType.Unknown,
            [var type] => type,
            _ => FactsPropertyType.Mixed,
        };

    // 202 with the flow id: no account exists until the mailed code comes back (D128, D185).
    private static async Task<Accepted<CreateAccountResponse>> CreateAccountAsync(
        CreateAccountRequest body,
        IPhoneVerifiedProofContext proof,
        OnboardingService onboarding,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(proof);

        // Compared here: it relates two things this request carried, and the service is handed an already
        // proved number. Ordinal, because both sides are canonical E.164.
        if (!string.Equals(proof.Proof.Phone, body.Contact.Phone, StringComparison.Ordinal))
        {
            throw new BadRequestException(OnboardingMessages.PhoneProofMismatch);
        }

        var flowId = await onboarding
            .CreateAccountAsync(body.ToRegistration(), cancellationToken);

        // The contract publishes no Location header, and the string overload is the one
        // that tolerates a null URI — the Uri overload throws on one.
        return TypedResults.Accepted((string?)null, new CreateAccountResponse(flowId));
    }

    private static async Task<Created<ConfirmAccountResponse>> ConfirmAccountAsync(
        ConfirmAccountRequest body,
        OnboardingService onboarding,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(onboarding);

        var granted = await onboarding
            .ConfirmAccountAsync(body.FlowId, body.Code, cancellationToken);

        return TypedResults.Created((string?)null, ConfirmAccountResponse.From(granted));
    }

    private static async Task<Ok<GetResultResponse>> GetResultAsync(
        IAuthContext caller,
        OnboardingService onboarding,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);

        var recall = await onboarding.GetResultAsync(CallerId.Of(caller), cancellationToken);

        return TypedResults.Ok(GetResultResponse.From(recall));
    }

    /// <summary>Records the answer, and queues it for HubSpot under marketing consent when it came with the shown figure.</summary>
    private static async Task<NoContent> AcceptEconomicCheckAsync(
        AcceptEconomicCheckRequest body,
        OnboardingService onboarding,
        IHubSpotUpload upload,
        ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(onboarding);
        ArgumentNullException.ThrowIfNull(upload);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        onboarding.AcceptEconomicCheck(body.AcceptedEconomicCheck);

        // The funnel counts every answer, but HubSpot only one given to a figure the caller saw.
        if (body.Result is not null)
        {
            await MarketingConsentGate.WriteAsync(
                body.Consents,
                loggerFactory,
                () => upload.RecordEconomicCheckAsync(body.Email, body.AcceptedEconomicCheck));
        }

        return TypedResults.NoContent();
    }

    [LoggerMessage(
        EventId = 80,
        Level = LogLevel.Warning,
        Message = "Calculation queued for HubSpot with incomplete property facts {Reason} {PropertyType}")]
    private static partial void LogFactsIncomplete(ILogger logger, string reason, string propertyType);

    [LoggerMessage(
        EventId = 87,
        Level = LogLevel.Warning,
        Message = "Calculation goes on without the bank it was sent {Reason}")]
    private static partial void LogBankDropped(ILogger logger, string reason);
}
