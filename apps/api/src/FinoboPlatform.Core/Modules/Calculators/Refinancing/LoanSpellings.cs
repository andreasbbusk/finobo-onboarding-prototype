using System.Collections.Frozen;
using FinoboPlatform.Calculator.Refinancing.Inputs;
using FinoboPlatform.Core.Modules.Loans;

namespace FinoboPlatform.Core.Modules.Calculators.Refinancing;

/// <summary>Every stored and wire spelling of a loan's kind, each with the engine value it stands for.</summary>
public static class LoanSpellings
{
    /// <summary>Who lent the money, by spelling.</summary>
    public static IReadOnlyDictionary<string, LoanCategory> Categories { get; } = Table<LoanCategory>(new()
    {
        [LoanCategories.Mortgage] = LoanCategory.Mortgage,
        [LoanCategories.BankLoan] = LoanCategory.BankLoan,
        [LoanCategories.CarLoan] = LoanCategory.CarLoan,
        [LoanCategories.ConsumerLoan] = LoanCategory.ConsumerLoan,
        [LoanCategories.StudentLoan] = LoanCategory.StudentLoan,
        [LoanCategories.FamilyLoan] = LoanCategory.FamilyLoan,
    });

    /// <summary>Whether the rate is fixed or variable, by spelling.</summary>
    public static IReadOnlyDictionary<string, RateType> RateTypes { get; } = Table<RateType>(new()
    {
        [LoanRateTypes.Fixed] = RateType.Fixed,
        [LoanRateTypes.Variable] = RateType.Variable,
    });

    /// <summary>Whether the loan repays its principal or pays only interest, by spelling.</summary>
    public static IReadOnlyDictionary<string, Repayment> Repayments { get; } = Table<Repayment>(new()
    {
        [LoanRepayments.Amortising] = Repayment.Amortising,
        [LoanRepayments.InterestOnly] = Repayment.InterestOnly,
    });

    // Ordinal, as the wire validation and the rate-type and repayment CHECKs compare: another casing is unknown.
    private static FrozenDictionary<string, TValue> Table<TValue>(Dictionary<string, TValue> spellings) =>
        spellings.ToFrozenDictionary(StringComparer.Ordinal);
}
