namespace FinoboPlatform.Core.Modules.Household;

/// <summary>What a new household's adults state about their money, each part optional.</summary>
/// <param name="CurrentBank">The HubSpot option value written onto the adults.</param>
/// <param name="FixedMonthlyExpenses">In kroner a month.</param>
/// <param name="FirstAdultSalary">The caller's.</param>
/// <param name="SecondAdultSalary">The second adult's, written onto their placeholder.</param>
public sealed record HouseholdEconomy(
    string? CurrentBank,
    decimal? FixedMonthlyExpenses,
    MonthlySalary? FirstAdultSalary,
    MonthlySalary? SecondAdultSalary)
{
    /// <summary>Nothing stated.</summary>
    public static HouseholdEconomy None { get; } = new(null, null, null, null);
}
