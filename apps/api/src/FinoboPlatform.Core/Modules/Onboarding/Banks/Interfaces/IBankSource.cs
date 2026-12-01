namespace FinoboPlatform.Core.Modules.Onboarding.Banks.Interfaces;

/// <summary>Where the bank list is kept up to date: the options of a HubSpot contact property.</summary>
public interface IBankSource
{
    /// <summary>The banks offered today, without the options HubSpot hides.</summary>
    Task<IReadOnlyList<BankOption>> ListAsync(CancellationToken cancellationToken);
}
