namespace FinoboPlatform.Calculator.Refinancing.Inputs;

/// <summary>The zone that decides how far a property value the customer entered is raised.</summary>
public enum PropertyZone
{
    /// <summary>The postcode is on the major-city list.</summary>
    MajorCity,

    /// <summary>Off the major-city list.</summary>
    Unknown,
}
