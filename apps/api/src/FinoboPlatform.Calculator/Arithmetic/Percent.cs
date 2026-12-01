namespace FinoboPlatform.Calculator.Arithmetic;

/// <summary>Conversions from a figure in percent, so 4 means 4 %.</summary>
public static class Percent
{
    /// <summary>The percent that makes a whole; an int, so an attribute's bound can name it too.</summary>
    public const int Whole = 100;

    /// <summary>The percent as a fraction of one, so 4 gives 0.04.</summary>
    public static decimal AsFraction(decimal percent) => percent / Whole;

    /// <summary>The part of the amount the percent stands for, so 4 % of 250 is 10.</summary>
    public static decimal Of(decimal amount, decimal percent) => amount * percent / Whole;
}
