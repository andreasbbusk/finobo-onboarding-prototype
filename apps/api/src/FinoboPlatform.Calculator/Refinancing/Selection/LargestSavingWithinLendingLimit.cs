using System.Numerics;
using FinoboPlatform.Calculator.Arithmetic;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Calculator.Refinancing.Selection.Interfaces;

namespace FinoboPlatform.Calculator.Refinancing.Selection;

/// <summary>Moves the whole loans that together save the most each month and fit under the lending limit.</summary>
public sealed class LargestSavingWithinLendingLimit : ILoanSelection
{
    /// <summary>The most loans a plan takes, so trying every set of them stays quick; the builder takes no more.</summary>
    public const int MaxLoans = 16;

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">There are more than <see cref="MaxLoans"/> loans.</exception>
    public LoanPlan Plan(IReadOnlyList<PricedLoan> loans, decimal lendingLimit)
    {
        ArgumentNullException.ThrowIfNull(loans);

        if (loans.Count > MaxLoans)
        {
            throw new ArgumentException($"A plan takes at most {MaxLoans} loans, but there are {loans.Count}.", nameof(loans));
        }

        int[] candidates = [.. Enumerable.Range(0, loans.Count).Where(position => IsWorthMoving(loans[position]))];
        var choices = new Choice[1 << candidates.Length];
        choices[0] = new Choice(Mask: 0, Saving: 0m, MovedDebt: 0m, Count: 0, StayingRoomDebt: RoomDebtOf(loans));
        var best = choices[0];

        // Every set is tried, which is exact; each extends the set without its lowest candidate, so it costs one step.
        for (var mask = 1; mask < choices.Length; mask++)
        {
            var lowest = BitOperations.TrailingZeroCount(mask);
            var choice = choices[mask] = choices[mask & (mask - 1)].With(mask, loans[candidates[lowest]]);

            if (choice.FitsUnder(lendingLimit) && choice.IsBetterThan(best))
            {
                best = choice;
            }
        }

        return PlanOf(best, candidates, loans, lendingLimit);
    }

    // A loan that costs no more as it is would only eat the saving of the others.
    private static bool IsWorthMoving(PricedLoan loan) => loan.Position.MonthlySavingIfMoved > 0m;

    private static decimal RoomDebtOf(IEnumerable<PricedLoan> loans) => loans.Sum(RoomDebtOf);

    private static decimal RoomDebtOf(PricedLoan loan) =>
        LoanCategoryFacts.UsesLendingRoom(loan.Loan) ? loan.Loan.RemainingDebt : 0m;

    private static LoanPlan PlanOf(Choice best, int[] candidates, IReadOnlyList<PricedLoan> loans, decimal lendingLimit)
    {
        var moved = candidates.Where((_, bit) => (best.Mask & (1 << bit)) != 0).ToHashSet();

        return new LoanPlan(
            [.. loans.Select((loan, position) => DecisionOf(loan, moved.Contains(position)))],
            NonNegative.Difference(lendingLimit, best.StayingRoomDebt));
    }

    private static LoanDecision DecisionOf(PricedLoan loan, bool isMoved) =>
        isMoved ? LoanDecision.Moved
        : IsWorthMoving(loan) ? LoanDecision.DoesNotFit
        : LoanDecision.CheaperAsItIs;

    /// <summary>One set of candidates, bit k standing for the k-th, with what moving it saves and borrows.</summary>
    private readonly record struct Choice(int Mask, decimal Saving, decimal MovedDebt, int Count, decimal StayingRoomDebt)
    {
        /// <summary>This set with one more candidate moved, as the set <paramref name="mask"/> names.</summary>
        public Choice With(int mask, PricedLoan loan) =>
            new(
                mask,
                Saving + loan.Position.MonthlySavingIfMoved,
                MovedDebt + loan.NewDebtShare,
                Count + 1,
                StayingRoomDebt - RoomDebtOf(loan));

        /// <summary>Whether the new principal and the staying mortgages together stay within the limit.</summary>
        public bool FitsUnder(decimal lendingLimit) => MovedDebt + StayingRoomDebt <= lendingLimit;

        // A tie goes to the lower moved debt, then to fewer loans, then to the set holding the earliest loan the
        // other lacks, so the plan never depends on the order the sets are tried in.
        /// <summary>Whether this set saves more than the other, or ties with it and wins the tie-break.</summary>
        public bool IsBetterThan(Choice other) =>
            Saving != other.Saving ? Saving > other.Saving
            : MovedDebt != other.MovedDebt ? MovedDebt < other.MovedDebt
            : Count != other.Count ? Count < other.Count
            : (Mask & LowestBit(Mask ^ other.Mask)) != 0;

        private static int LowestBit(int bits) => bits & -bits;
    }
}
