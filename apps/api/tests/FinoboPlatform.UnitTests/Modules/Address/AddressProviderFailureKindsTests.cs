using FinoboPlatform.Core.Modules.Address.Provider;
using Xunit;

namespace FinoboPlatform.UnitTests.Modules.Address;

/// <summary>The log spelling of each address-provider failure kind.</summary>
public sealed class AddressProviderFailureKindsTests
{
    /// <summary>Every declared kind, so a new one is covered without an edit here.</summary>
    public static TheoryData<AddressProviderFailureKind> EveryKind => new(Enum.GetValues<AddressProviderFailureKind>());

    [Theory]
    [MemberData(nameof(EveryKind))]
    public void Every_kind_has_a_wire_value(AddressProviderFailureKind kind) =>
        Assert.NotEmpty(AddressProviderFailureKinds.WireValue(kind));

    [Fact]
    public void An_integration_without_credentials_is_spelled_apart_from_no_connection() =>
        Assert.Equal("not_configured", AddressProviderFailureKinds.WireValue(AddressProviderFailureKind.NotConfigured));
}
