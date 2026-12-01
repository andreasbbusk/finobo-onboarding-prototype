using FinoboPlatform.Core.Modules.Onboarding.Banks;
using FinoboPlatform.Core.Modules.Onboarding.Banks.Interfaces;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary><c>platform.bank</c> in memory, counting its reads.</summary>
internal sealed class ScriptedBankRepository : IBankRepository
{
    /// <summary>What a read answers.</summary>
    internal IReadOnlyList<BankOption> Stored { get; set; } = [];

    /// <summary>Set to make the read fail instead of answering.</summary>
    internal Exception? ReadFailure { get; set; }

    /// <summary>How many reads were made.</summary>
    internal int Reads { get; private set; }

    public Task<StoredBanks> ReadAsync(CancellationToken cancellationToken)
    {
        Reads++;

        return ReadFailure is { } failure
            ? Task.FromException<StoredBanks>(failure)
            : Task.FromResult(new StoredBanks(Stored, DateTimeOffset.UnixEpoch));
    }

    public Task ReplaceAsync(IReadOnlyList<BankOption> banks, DateTimeOffset refreshedAt, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}
