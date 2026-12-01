using FinoboPlatform.Core.Auth;
using Xunit;

namespace FinoboPlatform.UnitTests.Auth;

public sealed class RevocationFloorTests
{
    private static readonly DateTimeOffset Revoked = new(2026, 9, 9, 11, 13, 12, 668, TimeSpan.Zero);

    [Fact]
    public void Corrects_an_issuance_by_the_backdate_this_tenant_applies()
    {
        Assert.Equal(TimeSpan.FromSeconds(301), RevocationFloor.IssuanceBackdate);
    }

    [Fact]
    public void A_null_floor_refuses_nothing()
    {
        Assert.False(RevocationFloor.Refuses(floor: null, DateTimeOffset.MinValue));
    }

    [Fact]
    public void Refuses_a_token_whose_corrected_issuance_precedes_the_floor()
    {
        var floor = RevocationFloor.From(Revoked);
        var issuedAt = floor - RevocationFloor.IssuanceBackdate - TimeSpan.FromSeconds(1);

        Assert.True(RevocationFloor.Refuses(floor, issuedAt));
    }

    [Fact]
    public void Accepts_a_token_whose_corrected_issuance_follows_the_floor()
    {
        var floor = RevocationFloor.From(Revoked);
        var issuedAt = floor - RevocationFloor.IssuanceBackdate + TimeSpan.FromSeconds(1);

        Assert.False(RevocationFloor.Refuses(floor, issuedAt));
    }

    [Fact]
    public void Refuses_a_raw_issuance_only_because_the_correction_is_applied()
    {
        var floor = RevocationFloor.From(Revoked);
        var issuedAt = floor - RevocationFloor.IssuanceBackdate;

        Assert.False(RevocationFloor.Refuses(floor, issuedAt));
        Assert.True(floor > issuedAt);
    }

    [Fact]
    public void Truncates_the_floor_to_the_second_the_revocation_fell_in()
    {
        var floor = RevocationFloor.From(Revoked);

        Assert.Equal(new DateTimeOffset(2026, 9, 9, 11, 13, 12, 0, TimeSpan.Zero), floor);
        Assert.True(floor <= Revoked);
    }

    [Fact]
    public void Accepts_a_session_issued_in_the_same_second_as_the_revocation()
    {
        var issuedAt = Revoked - RevocationFloor.IssuanceBackdate;
        var truncatedIssuance = issuedAt - TimeSpan.FromTicks(issuedAt.UtcTicks % TimeSpan.TicksPerSecond);

        Assert.False(RevocationFloor.Refuses(RevocationFloor.From(Revoked), truncatedIssuance));
        Assert.True(RevocationFloor.Refuses(Revoked, truncatedIssuance));
    }
}
