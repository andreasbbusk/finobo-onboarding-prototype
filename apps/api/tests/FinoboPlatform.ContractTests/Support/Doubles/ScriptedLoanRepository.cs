using FinoboPlatform.Core.Modules.Loans;
using FinoboPlatform.Core.Modules.Loans.Interfaces;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>Stands in for the loan repository; <c>LoanRepositoryTests</c> covers the query, the scope and the whitelist.</summary>
internal sealed class ScriptedLoanRepository : ILoanRepository
{
    /// <summary>
    /// The two loans the stored fixture holds — a mortgage and a bank loan, the pair the
    /// integration harness seeds, so the arithmetic on the wire is checkable by hand.
    /// </summary>
    internal static readonly IReadOnlyList<Loan> StoredLoans =
    [
        new Loan
        {
            Id = Guid.Parse("5f0f6b18-1a2c-4f47-9c1e-0b2d7a3e9c41"),
            PropertyId = Guid.Parse("3d9a1c72-8e45-4b6f-a013-7c2e5d8b4f19"),
            Category = "realkredit",
            RateType = "variabel",
            InterestRate = 3.5m,
            RemainingTermYears = 20,
            RemainingDebt = 1_250_000m,
            Repayment = null,
            Note = null,
            VariableSubtype = "f5",
            OtherVariableRateType = null,
            RefinancingDate = new DateOnly(2027, 1, 1),
        },
        new Loan
        {
            Id = Guid.Parse("c1c8b0a4-6d3e-4a2b-8f55-9e7d4c1a2b33"),
            PropertyId = null,
            Category = "banklaan",
            RateType = "fast",
            InterestRate = 6m,
            RemainingTermYears = 8,
            RemainingDebt = 300_000m,
            Repayment = null,
            Note = null,
            VariableSubtype = null,
            OtherVariableRateType = null,
            RefinancingDate = null,
        },
    ];

    /// <summary>What the read answers.</summary>
    internal IReadOnlyList<Loan> Loans { get; set; } = StoredLoans;

    /// <summary>Set to make the read fail instead of answering.</summary>
    internal Exception? Failure { get; set; }

    public Task<IReadOnlyList<Loan>> ListForCallerAsync(Guid authUserId, CancellationToken cancellationToken) =>
        Failure is null
            ? Task.FromResult(Loans)
            : Task.FromException<IReadOnlyList<Loan>>(Failure);
}
