namespace FinoboPlatform.Core.Modules.Onboarding.Banks.Interfaces;

/// <summary><c>platform.bank</c>, the copy of the bank list that requests are served from.</summary>
public interface IBankRepository
{
    /// <summary>Every stored bank, and when they were stored.</summary>
    Task<StoredBanks> ReadAsync(CancellationToken cancellationToken);

    /// <summary>Replaces every row with <paramref name="banks"/> in one transaction, so a bank no longer offered goes.</summary>
    Task ReplaceAsync(IReadOnlyList<BankOption> banks, DateTimeOffset refreshedAt, CancellationToken cancellationToken);
}
