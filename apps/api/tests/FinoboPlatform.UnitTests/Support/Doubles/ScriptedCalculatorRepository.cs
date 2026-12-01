using FinoboPlatform.Core.Modules.Calculators;
using FinoboPlatform.Core.Modules.Calculators.Interfaces;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>
/// Stands in for the calculator module's two database calls, since the failure policy is decided
/// above <see cref="ICalculatorRepository"/>; <c>CalculatorRepositoryTests</c> covers the adapter.
/// </summary>
internal sealed class ScriptedCalculatorRepository : ICalculatorRepository
{
    private readonly List<PersistedRun> _persisted = [];

    private readonly List<Guid> _lookups = [];

    /// <summary>What the person lookup answers with. Null is "no person row".</summary>
    internal Guid? PersonId { get; set; } = Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa");

    /// <summary>Thrown instead of answering the person lookup.</summary>
    internal Exception? PersonFailure { get; set; }

    /// <summary>What the persist answers with. The refusal path never throws.</summary>
    internal CalculatorRunOutcome Outcome { get; set; } = CalculatorRunOutcome.Written;

    /// <summary>Every persist it was asked to make, in order.</summary>
    internal IReadOnlyList<PersistedRun> Persisted => _persisted;

    /// <summary>Every account the person lookup was asked about, in order.</summary>
    internal IReadOnlyList<Guid> LookedUp => _lookups;

    /// <summary>Records the account, then answers <see cref="PersonId"/> or fails.</summary>
    public Task<Guid?> FindPersonIdAsync(Guid authUserId, CancellationToken cancellationToken)
    {
        _lookups.Add(authUserId);

        return PersonFailure is null ? Task.FromResult(PersonId) : Task.FromException<Guid?>(PersonFailure);
    }

    /// <summary>Records the run and answers <see cref="Outcome"/>; it never throws.</summary>
    public Task<CalculatorRunOutcome> PersistRunAsync(
        Guid personId,
        string calculatorKey,
        CalculatedRun run,
        CancellationToken cancellationToken)
    {
        _persisted.Add(new PersistedRun(personId, calculatorKey, run));

        return Task.FromResult(Outcome);
    }

    /// <summary>One persist the service asked for.</summary>
    /// <param name="PersonId">Who it was written for.</param>
    /// <param name="CalculatorKey">Which calculator produced it.</param>
    /// <param name="Run">The loan ids, the engine's input and result, and the summary.</param>
    internal sealed record PersistedRun(Guid PersonId, string CalculatorKey, CalculatedRun Run);
}
