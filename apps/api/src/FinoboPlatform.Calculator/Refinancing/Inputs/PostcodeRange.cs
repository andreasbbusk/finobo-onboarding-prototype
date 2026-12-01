namespace FinoboPlatform.Calculator.Refinancing.Inputs;

/// <summary>The postcodes from <c>First</c> to <c>Last</c>, both included.</summary>
public readonly record struct PostcodeRange(int First, int Last)
{
    /// <summary>Whether the postcode lies in the range.</summary>
    public bool Contains(int postcode) => postcode >= First && postcode <= Last;
}
