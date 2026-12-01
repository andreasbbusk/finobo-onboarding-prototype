namespace FinoboPlatform.Calculator.Refinancing.Inputs;

/// <summary>The lender's loan a live market rate was quoted for, kept so the audit can name it.</summary>
/// <param name="Institute">The mortgage institute, such as Totalkredit.</param>
/// <param name="Variant">The loan variant, such as FKort.</param>
public sealed record QuotedLoan(string Institute, string Variant);
