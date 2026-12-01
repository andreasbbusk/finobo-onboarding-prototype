using FinoboPlatform.Core.Auth.PlusAddresses;
using FinoboPlatform.Core.Errors;
using Xunit;

namespace FinoboPlatform.UnitTests.Auth;

/// <summary>The one decision every entry point asks: may this address hold an account.</summary>
public sealed class PlusAddressPolicyTests
{
    private const PlusAddressMode Strict = PlusAddressMode.RefuseAll;

    private const PlusAddressMode FinoboOnly = PlusAddressMode.FinoboDomainOnly;

    public static TheoryData<PlusAddressMode, string, bool> Decisions => new()
    {
        { Strict, "kunde@finobo.dk", true },
        { Strict, "kunde@gmail.com", true },
        { Strict, "kunde+test@gmail.com", false },
        { Strict, "kunde+test@finobo.dk", false },
        { Strict, "kunde+test@FINOBO.DK", false },
        { Strict, "kunde+test@beta.finobo.dk", false },
        { FinoboOnly, "kunde@finobo.dk", true },
        { FinoboOnly, "kunde@gmail.com", true },
        { FinoboOnly, "kunde+test@gmail.com", false },
        { FinoboOnly, "kunde+test@finobo.dk", true },
        { FinoboOnly, "kunde+test@FINOBO.DK", true },
        { FinoboOnly, "kunde+test@beta.finobo.dk", false },
        { FinoboOnly, "kunde+test@ikkefinobo.dk", false },
        { FinoboOnly, "kunde+test@finobo.dk.example.com", false },
    };

    [Theory]
    [MemberData(nameof(Decisions))]
    public void Decides_by_the_local_part_and_the_exact_domain(PlusAddressMode mode, string address, bool allowed) =>
        Assert.Equal(allowed, new PlusAddressPolicy(mode).Allows(address));

    // Split at the first @, this local part would carry no plus.
    [Theory]
    [InlineData(Strict, false)]
    [InlineData(FinoboOnly, true)]
    public void Reads_the_local_part_up_to_the_last_at_sign(PlusAddressMode mode, bool allowed) =>
        Assert.Equal(allowed, new PlusAddressPolicy(mode).Allows("kunde@gmail.com+x@finobo.dk"));

    [Theory]
    [InlineData(Strict)]
    [InlineData(FinoboOnly)]
    public void Ignores_a_plus_in_the_domain(PlusAddressMode mode) =>
        Assert.True(new PlusAddressPolicy(mode).Allows("kunde@fi+nobo.dk"));

    [Theory]
    [InlineData(Strict)]
    [InlineData(FinoboOnly)]
    public void Refuses_a_plus_with_no_domain_to_compare(PlusAddressMode mode) =>
        Assert.False(new PlusAddressPolicy(mode).Allows("kunde+test"));

    [Theory]
    [InlineData(Strict)]
    [InlineData(FinoboOnly)]
    public void Allows_an_absent_address(PlusAddressMode mode) =>
        Assert.True(new PlusAddressPolicy(mode).Allows(null));

    [Theory]
    [InlineData(Strict, PlusAddressPolicy.RefusedMessage)]
    [InlineData(FinoboOnly, PlusAddressPolicy.RefusedOutsideFinoboMessage)]
    public void A_refusal_is_a_request_validation_failure_on_the_email_field(PlusAddressMode mode, string message)
    {
        var refused = Assert.Throws<BadRequestException>(
            () => new PlusAddressPolicy(mode).ThrowIfRefused("kunde+test@gmail.com"));

        Assert.Equal(400, refused.Status);
        Assert.Equal(ApiErrorCode.BadRequest, refused.Code);
        Assert.Equal(BadRequestException.RequestValidationFailed, refused.Message);

        var details = Assert.IsAssignableFrom<IReadOnlyDictionary<string, string[]>>(refused.Details);
        Assert.Equal([PlusAddressPolicy.Field], details.Keys);
        Assert.Equal([message], details[PlusAddressPolicy.Field]);
    }

    [Fact]
    public void An_allowed_address_passes_without_a_throw() =>
        Assert.Null(Record.Exception(() => new PlusAddressPolicy(FinoboOnly).ThrowIfRefused("kunde+test@finobo.dk")));
}
