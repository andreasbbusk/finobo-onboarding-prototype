using FinoboPlatform.Calculator.Arithmetic;
using FinoboPlatform.Calculator.Salary;

namespace FinoboPlatform.Core.Modules.Household;

/// <summary>An adult's gross monthly salary in whole kroner, with the net it is estimated to leave.</summary>
public readonly record struct MonthlySalary(decimal Gross, decimal Net)
{
    /// <summary>The salary of a gross in kroner a month, rounded to whole kroner as the estimate takes it.</summary>
    public static MonthlySalary FromGross(decimal gross)
    {
        var wholeKroner = Rounding.Nearest(gross);

        return new MonthlySalary(wholeKroner, NetSalary.Monthly(wholeKroner));
    }
}
