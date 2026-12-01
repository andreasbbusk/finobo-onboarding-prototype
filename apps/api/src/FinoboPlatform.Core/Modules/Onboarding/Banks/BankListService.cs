using System.Globalization;
using FinoboPlatform.Core.Errors;
using FinoboPlatform.Core.Modules.Address.Enrichment;
using FinoboPlatform.Core.Modules.Loans;
using FinoboPlatform.Core.Modules.Onboarding.Banks.Interfaces;

namespace FinoboPlatform.Core.Modules.Onboarding.Banks;

/// <summary>The banks a customer can pick in onboarding. See <c>docs/api/modules/onboarding.md</c>.</summary>
public sealed class BankListService(IBankRepository banks, IBankListRefresh refresh, TimeProvider clock)
{
    // Danish collation puts Æ, Ø and Å after Z, where a customer looks for them.
    private static readonly StringComparer DanishOrder =
        StringComparer.Create(CultureInfo.GetCultureInfo("da-DK"), ignoreCase: false);

    /// <summary>The real banks and the option for another bank, refreshed first where the stored list is stale.</summary>
    /// <exception cref="ServiceUnavailableException">Nothing is stored and the refresh failed.</exception>
    public async Task<BankList> ListAsync(CancellationToken cancellationToken)
    {
        var offered = await OfferedAsync(cancellationToken);

        return new BankList(
            [.. offered.Where(bank => !bank.IsOther).OrderBy(bank => bank.Name, DanishOrder)],
            offered.FirstOrDefault(bank => bank.IsOther));
    }

    /// <summary>The stored bank under exactly this name, without the refresh <see cref="ListAsync"/> may run.</summary>
    /// <returns><see langword="null"/> where no stored bank has that name.</returns>
    /// <exception cref="InternalErrorException">The stored list could not be read.</exception>
    public Task<BankOption?> FindAsync(string name, CancellationToken cancellationToken) =>
        FirstStoredAsync([name], bank => bank.Name, cancellationToken);

    /// <summary>
    /// The stored bank the loans point to: each mortgage's submitter, then each bank loan's lender, in the provider's
    /// order within each, and the first stored CVR wins. Without the refresh <see cref="ListAsync"/> may run.
    /// </summary>
    /// <returns><see langword="null"/> where no stored bank has any of the loans' CVRs.</returns>
    /// <exception cref="InternalErrorException">The stored list could not be read.</exception>
    public async Task<BankOption?> SuggestAsync(IReadOnlyList<RegisteredLoan> loans, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(loans);

        // A mortgage's lender is the institute, which is not a bank the customer can pick; its submitter is.
        string[] cvrs =
        [
            .. loans.Where(loan => loan.Category == LoanCategories.Mortgage).Select(loan => loan.RegistrationSubmitterCvr).OfType<string>(),
            .. loans.Where(loan => loan.Category == LoanCategories.BankLoan).Select(loan => loan.LenderCvr).OfType<string>(),
        ];

        return cvrs.Length == 0 ? null : await FirstStoredAsync(cvrs, bank => bank.HubSpotValue, cancellationToken);
    }

    private async Task<BankOption?> FirstStoredAsync(
        IReadOnlyList<string> keys,
        Func<BankOption, string> field,
        CancellationToken cancellationToken)
    {
        var stored = (await banks.ReadAsync(cancellationToken)).Banks;

        return keys
            .Select(key => stored.FirstOrDefault(bank => string.Equals(field(bank), key, StringComparison.Ordinal)))
            .FirstOrDefault(bank => bank is not null);
    }

    private async Task<IReadOnlyList<BankOption>> OfferedAsync(CancellationToken cancellationToken)
    {
        var stored = await banks.ReadAsync(cancellationToken);

        // A failed refresh leaves the stored rows to serve; the refresh has already reported it.
        if (BankRefreshSchedule.IsStale(stored.RefreshedAt, clock.GetUtcNow())
            && await refresh.RefreshAsync().WaitAsync(cancellationToken))
        {
            stored = await banks.ReadAsync(cancellationToken);
        }

        if (stored.Banks.Count == 0)
        {
            throw new ServiceUnavailableException(OnboardingMessages.BanksUnavailable);
        }

        return stored.Banks;
    }
}
