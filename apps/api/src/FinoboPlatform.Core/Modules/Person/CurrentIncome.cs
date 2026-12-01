namespace FinoboPlatform.Core.Modules.Person;

/// <summary>One adult's current income. The latest recorded pair.</summary>
/// <param name="GrossIncomeMonthly">Gross monthly income in kroner.</param>
/// <param name="NetIncomeMonthly">Net monthly income in kroner. Never above the gross figure.</param>
public sealed record CurrentIncome(decimal GrossIncomeMonthly, decimal NetIncomeMonthly);
