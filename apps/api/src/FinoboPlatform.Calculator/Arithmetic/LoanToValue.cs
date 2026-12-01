namespace FinoboPlatform.Calculator.Arithmetic;

/// <summary>Debt as a fraction of the value of the property it is secured on.</summary>
public static class LoanToValue
{
    /// <summary>The debt divided by the value.</summary>
    /// <returns>Null when the value is zero or less, which would divide by zero or give a fraction with no meaning.</returns>
    public static decimal? Of(decimal debt, decimal value) => value > 0m ? debt / value : null;
}
