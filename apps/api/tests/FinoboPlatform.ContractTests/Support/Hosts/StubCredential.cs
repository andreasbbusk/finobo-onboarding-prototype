namespace FinoboPlatform.ContractTests.Support.Hosts;

/// <summary>What a request to a stub presents.</summary>
internal enum StubCredential
{
    /// <summary>Nothing: the stub is unguarded.</summary>
    None,

    /// <summary>A customer's bearer token, for a stub mapped with <c>.RequireAuth()</c>.</summary>
    Session,

    /// <summary>The phone-verified proof cookie, for a stub mapped with <c>.RequirePhoneVerifiedProof()</c>.</summary>
    PhoneVerifiedProof,
}
