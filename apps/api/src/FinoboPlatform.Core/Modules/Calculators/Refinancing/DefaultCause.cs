namespace FinoboPlatform.Core.Modules.Calculators.Refinancing;

/// <summary>Why a loan's field took a default.</summary>
public enum DefaultCause
{
    /// <summary>The field was empty, or a term was stated as 0.</summary>
    Missing,

    /// <summary>The field held a spelling no table lists.</summary>
    Unrecognised,
}
