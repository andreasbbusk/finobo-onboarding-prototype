namespace FinoboPlatform.Core.Modules.Calculators.Refinancing;

/// <summary>Why a request's base data cannot be calculated.</summary>
public enum NotCalculableReason
{
    /// <summary>No value is known for the property.</summary>
    NoPropertyValue,

    /// <summary>The property's value lies outside what the engine takes, such as a negative one.</summary>
    PropertyValueOutOfRange,

    /// <summary>The property's value source names no known source.</summary>
    ValueSourceUndefined,

    /// <summary>No postcode is known for the property.</summary>
    NoPostcode,

    /// <summary>The postcode lies outside the Danish range.</summary>
    PostcodeOutOfRange,

    /// <summary>The request carries no loans.</summary>
    NoLoans,

    /// <summary>The request carries more loans than the engine takes.</summary>
    TooManyLoans,

    /// <summary>A loan states no rate, which no default can stand in for.</summary>
    LoanRateMissing,

    /// <summary>A loan's rate lies outside what the engine takes.</summary>
    LoanRateOutOfRange,

    /// <summary>A loan's term lies outside what the engine takes, once a missing term has its default.</summary>
    LoanTermOutOfRange,

    /// <summary>A loan's debt lies outside what the engine takes, such as a negative one.</summary>
    LoanDebtOutOfRange,
}
