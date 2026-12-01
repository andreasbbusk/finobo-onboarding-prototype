using FinoboPlatform.Core.Modules.Onboarding.Banks;
using FinoboPlatform.Core.Modules.Onboarding.Banks.Interfaces;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary><c>platform.bank</c> in memory: a test sets what is stored, and reads back what a refresh wrote.</summary>
internal sealed class ScriptedBankRepository : IBankRepository
{
    /// <summary>What a read answers; a replace overwrites it.</summary>
    internal StoredBanks Stored { get; set; } = new([], null);

    /// <summary>Set to make the read fail instead of answering.</summary>
    internal Exception? ReadFailure { get; set; }

    /// <summary>How many replaces were made.</summary>
    internal int Replaces { get; private set; }

    public Task<StoredBanks> ReadAsync(CancellationToken cancellationToken) =>
        ReadFailure is { } failure ? Task.FromException<StoredBanks>(failure) : Task.FromResult(Stored);

    public Task ReplaceAsync(IReadOnlyList<BankOption> banks, DateTimeOffset refreshedAt, CancellationToken cancellationToken)
    {
        // As the table reads back: with no rows there is no refresh time.
        Stored = new StoredBanks(banks, banks.Count == 0 ? null : refreshedAt);
        Replaces++;

        return Task.CompletedTask;
    }
}
