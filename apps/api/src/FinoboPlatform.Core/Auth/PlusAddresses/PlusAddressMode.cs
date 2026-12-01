namespace FinoboPlatform.Core.Auth.PlusAddresses;

/// <summary>Which email addresses with a <c>+</c> before the <c>@</c> may hold an account.</summary>
public enum PlusAddressMode
{
    /// <summary>None may; the production rule.</summary>
    RefuseAll,

    /// <summary>Only those on <c>finobo.dk</c>, which sign-up tests on the shared dev tenant use.</summary>
    FinoboDomainOnly,
}
