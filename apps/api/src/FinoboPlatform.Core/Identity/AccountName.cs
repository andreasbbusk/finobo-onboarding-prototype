namespace FinoboPlatform.Core.Identity;

/// <summary>The name the directory shows for an account, taken from the person row it owns.</summary>
public sealed record AccountName(string GivenName, string Surname)
{
    /// <summary>First name first, as a directory listing shows it.</summary>
    public string DisplayName => $"{GivenName} {Surname}";
}
