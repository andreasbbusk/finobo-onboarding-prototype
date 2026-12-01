namespace FinoboPlatform.Core.Contracts;

/// <summary>The length bounds shared by request fields that carry a person's name.</summary>
public static class PersonName
{
    /// <summary>Shortest accepted name after trimming.</summary>
    public const int MinimumLength = 1;

    /// <summary>Longest accepted name after trimming.</summary>
    public const int MaximumLength = 120;
}
