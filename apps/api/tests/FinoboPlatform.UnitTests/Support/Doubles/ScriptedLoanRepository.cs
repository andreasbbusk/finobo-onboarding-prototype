using FinoboPlatform.Core.Modules.Loans;
using FinoboPlatform.Core.Modules.Loans.Interfaces;

namespace FinoboPlatform.UnitTests.Support.Doubles;

/// <summary>
/// Stands in for the loan repository, recording which caller it was asked about;
/// <c>LoanRepositoryTests</c> covers the query, the scope and the SQLSTATE whitelist.
/// </summary>
internal sealed class ScriptedLoanRepository : ILoanRepository
{
    private readonly List<Guid> _callers = [];

    /// <summary>What the read answers with.</summary>
    internal IReadOnlyList<Loan> Loans { get; set; } = [];

    /// <summary>Thrown instead of answering.</summary>
    internal Exception? Failure { get; set; }

    /// <summary>Every account it was asked about, in order.</summary>
    internal IReadOnlyList<Guid> AskedAbout => _callers;

    /// <summary>Records the account, then answers <see cref="Loans"/> or fails.</summary>
    public Task<IReadOnlyList<Loan>> ListForCallerAsync(Guid authUserId, CancellationToken cancellationToken)
    {
        _callers.Add(authUserId);

        return Failure is null
            ? Task.FromResult(Loans)
            : Task.FromException<IReadOnlyList<Loan>>(Failure);
    }

    /// <summary>A loan carrying only what the calculator reads, every other column null.</summary>
    internal static Loan Owing(Guid id, decimal? remainingDebt) => Owing(id, remainingDebt, null);

    /// <summary>A loan carrying a debt and a rate, which is what the dashboard's figures read.</summary>
    internal static Loan Owing(Guid id, decimal? remainingDebt, decimal? interestRate) =>
        new()
        {
            Id = id,
            PropertyId = null,
            Category = null,
            RateType = null,
            InterestRate = interestRate,
            RemainingTermYears = null,
            RemainingDebt = remainingDebt,
            Repayment = null,
            Note = null,
            VariableSubtype = null,
            OtherVariableRateType = null,
            RefinancingDate = null,
        };
}
