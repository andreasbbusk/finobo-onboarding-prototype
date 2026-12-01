using FinoboPlatform.Core.Modules.Onboarding.Banks;
using FinoboPlatform.Core.Modules.Onboarding.Banks.Interfaces;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>Stands in for HubSpot's bank property: answers a scripted list, or fails.</summary>
internal sealed class ScriptedBankSource : IBankSource
{
    private int _calls;

    /// <summary>What a read answers.</summary>
    internal IReadOnlyList<BankOption> Offered { get; set; } = [];

    /// <summary>Thrown instead of an answer, where set.</summary>
    internal Exception? Failure { get; set; }

    /// <summary>Awaited before answering, so a test can hold a read open; a read whose token is cancelled throws.</summary>
    internal Task Gate { get; set; } = Task.CompletedTask;

    /// <summary>How many reads were made.</summary>
    internal int Calls => Volatile.Read(ref _calls);

    public async Task<IReadOnlyList<BankOption>> ListAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        await Gate.WaitAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        return Failure is { } failure ? throw failure : Offered;
    }
}
