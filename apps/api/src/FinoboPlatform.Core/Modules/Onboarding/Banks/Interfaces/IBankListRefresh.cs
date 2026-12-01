namespace FinoboPlatform.Core.Modules.Onboarding.Banks.Interfaces;

/// <summary>Copies the bank list from its source into <c>platform.bank</c>.</summary>
public interface IBankListRefresh
{
    /// <summary>Refreshes once, joins the refresh already running, or skips while a recent failure cools down.</summary>
    /// <returns>Whether it succeeded; a failure is reported by the refresh itself, and a skip reads as one.</returns>
    Task<bool> RefreshAsync();
}
