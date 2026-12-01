namespace FinoboPlatform.Core.Modules.Person;

/// <summary>
/// One adult's recorded income, oldest first. The last element of each list is current.
/// Empty lists are no economy — children never have a row.
/// </summary>
/// <param name="GrossIncomeMonthly">Gross monthly income in kroner. The latest figure.</param>
/// <param name="NetIncomeMonthly">Net monthly income in kroner. Never above the gross figure.</param>
/// <param name="GrossIncomeHistory">Every recorded gross figure, oldest first. Last element is current.</param>
/// <param name="NetIncomeHistory">Every recorded net figure, oldest first. Last element is current.</param>
public sealed record EconomySnapshot(
    decimal GrossIncomeMonthly,
    decimal NetIncomeMonthly,
    IReadOnlyList<decimal> GrossIncomeHistory,
    IReadOnlyList<decimal> NetIncomeHistory)
{
    /// <summary>
    /// Current from the last recorded figures, oldest first. Empty histories are no economy.
    /// </summary>
    public static EconomySnapshot? Of(
        IReadOnlyList<decimal> grossIncomeHistory,
        IReadOnlyList<decimal> netIncomeHistory)
    {
        ArgumentNullException.ThrowIfNull(grossIncomeHistory);
        ArgumentNullException.ThrowIfNull(netIncomeHistory);

        if (grossIncomeHistory.Count == 0 && netIncomeHistory.Count == 0)
        {
            return null;
        }

        if (grossIncomeHistory.Count != netIncomeHistory.Count)
        {
            throw new ArgumentException(
                "Gross and net income histories must have the same length.",
                nameof(netIncomeHistory));
        }

        return new EconomySnapshot(
            grossIncomeHistory[^1],
            netIncomeHistory[^1],
            grossIncomeHistory,
            netIncomeHistory);
    }

    /// <summary>What an income write does to the latest row.</summary>
    public enum Correction
    {
        Same,
        Rewrite,
        Append,
    }

    /// <summary>Same figures stay. A different pair rewrites the latest row inside <see cref="PersonFieldRules.IncomeCorrectionWindow"/>.</summary>
    public static Correction CorrectionOf(
        decimal currentGross,
        decimal currentNet,
        DateTimeOffset writtenAt,
        decimal nextGross,
        decimal nextNet,
        DateTimeOffset now)
    {
        if (nextGross == currentGross && nextNet == currentNet)
        {
            return Correction.Same;
        }

        return now - writtenAt <= PersonFieldRules.IncomeCorrectionWindow
            ? Correction.Rewrite
            : Correction.Append;
    }
}
