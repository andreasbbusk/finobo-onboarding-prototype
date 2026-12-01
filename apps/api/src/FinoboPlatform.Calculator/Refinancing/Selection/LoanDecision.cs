namespace FinoboPlatform.Calculator.Refinancing.Selection;

/// <summary>What a profile's plan does with one loan: moves it, or keeps it and says why.</summary>
public enum LoanDecision
{
    /// <summary>The loan is moved into the new loan.</summary>
    Moved,

    /// <summary>The loan stays: moving it would save money, but it does not fit under the lending limit.</summary>
    DoesNotFit,

    /// <summary>The loan stays: it costs no more as it is than its share of the new loan would.</summary>
    CheaperAsItIs,
}
