using FinoboPlatform.Core.Modules.Loans;

namespace FinoboPlatform.Infrastructure.Raadtilbolig.Mapping;

/// <summary>The provider's rate variants that our rate types and variable subtypes name.</summary>
internal static class LoanVariants
{
    /// <summary>A fixed-rate loan.</summary>
    internal const string Fixed = "Fastforrentet";

    /// <summary>A loan on the six-month CITA rate, which advisers call F-kort.</summary>
    internal const string Cita6 = "CITA6";

    /// <summary>Our <see cref="LoanRateTypes"/> value: fixed for the fixed variant, variable for any other, null for none.</summary>
    internal static string? RateType(string? variant) => variant switch
    {
        null => null,
        Fixed => LoanRateTypes.Fixed,
        _ => LoanRateTypes.Variable,
    };

    /// <summary><see cref="LoanVariableSubtypes.FKort"/> for CITA6, and null for any other variant.</summary>
    internal static string? VariableSubtype(string? variant) =>
        variant == Cita6 ? LoanVariableSubtypes.FKort : null;
}
