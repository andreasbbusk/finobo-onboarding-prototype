namespace FinoboPlatform.Api.Modules.Onboarding;

/// <summary>
/// The paths, the tag and the operation ids this module publishes. An operation id names
/// the client's route constant: <c>createAccount</c> becomes <c>CREATE_ACCOUNT_ROUTE</c>.
/// </summary>
internal static class OnboardingRoutes
{
    /// <summary>The module's route prefix.</summary>
    internal const string Onboarding = "/onboarding";

    /// <summary>The OpenAPI tag every route here carries.</summary>
    internal const string Tag = "onboarding";

    /// <summary>The pre-account case, persisted and its registration opened.</summary>
    internal const string CreateAccount = "/create-account";

    /// <summary>Redemption of the code that registration mailed.</summary>
    internal const string ConfirmAccount = "/confirm-account";

    /// <summary>The caller's stored calculator figures.</summary>
    internal const string Result = "/result";

    /// <summary>The caller's answer to the economic check.</summary>
    internal const string EconomicCheck = "/economic-check";

    /// <summary>The initial lead, sent from the contact step before the number is proved.</summary>
    internal const string Lead = "/lead";

    /// <summary>The case calculated before an account exists, and queued for HubSpot under marketing consent.</summary>
    internal const string Calculate = "/calculate";

    /// <summary>The Danish banks a customer can name as their current bank.</summary>
    internal const string Banks = "/banks";

    /// <summary>A household's typical fixed monthly expenses.</summary>
    internal const string FixedExpensesEstimate = "/fixed-expenses-estimate";

    /// <summary>Operation id for <c>POST /onboarding/create-account</c>.</summary>
    internal const string CreateAccountOperation = "createAccount";

    /// <summary>Operation id for <c>POST /onboarding/confirm-account</c>.</summary>
    internal const string ConfirmAccountOperation = "confirmAccount";

    /// <summary>Operation id for <c>GET /onboarding/result</c>.</summary>
    internal const string GetResultOperation = "getResult";

    /// <summary>Operation id for <c>POST /onboarding/economic-check</c>.</summary>
    internal const string AcceptEconomicCheckOperation = "acceptEconomicCheck";

    /// <summary>Operation id for <c>POST /onboarding/lead</c>.</summary>
    internal const string SubmitLeadOperation = "submitLead";

    /// <summary>Operation id for <c>POST /onboarding/calculate</c>.</summary>
    internal const string CalculateRefinancingOperation = "calculateRefinancing";

    /// <summary>Operation id for <c>GET /onboarding/banks</c>.</summary>
    internal const string ListBanksOperation = "listBanks";

    /// <summary>Operation id for <c>POST /onboarding/fixed-expenses-estimate</c>.</summary>
    internal const string EstimateFixedExpensesOperation = "estimateFixedExpenses";
}
