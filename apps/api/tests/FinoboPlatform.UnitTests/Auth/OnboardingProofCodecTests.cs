using FinoboPlatform.Core.Auth.Proofs;
using Xunit;

namespace FinoboPlatform.UnitTests.Auth;

/// <summary>
/// The code digest, pinned because it travels in the signed challenge: a change invalidates every
/// challenge in flight.
/// </summary>
public sealed class OnboardingProofCodecTests
{
    private const string Secret = "test-proxy-secret";

    private const string Phone = "+4512345678";

    private static readonly DateTimeOffset ExpiresAt = DateTimeOffset.UnixEpoch.AddSeconds(1_800);

    private static readonly OnboardingProofCodec Codec = new(Secret);

    [Theory]
    [InlineData("1234", "9b79cd5e416886e85e61e8b1cc7461da024f90325779d90a13a2cc7ed7b362dc")]
    [InlineData("0000", "9731fc115cab04ce9da7bbeea0660df04b2ec206b30a7693e346498e1ca1743d")]
    public void Digests_a_code_as_lowercase_hex_hmac_sha256(string code, string digest) =>
        Assert.Equal(digest, Codec.Digest(Phone, ExpiresAt, code));

    [Fact]
    public void A_digest_cannot_be_reproduced_without_the_secret() =>
        Assert.NotEqual(
            Codec.Digest(Phone, ExpiresAt, "1234"),
            new OnboardingProofCodec("another-secret").Digest(Phone, ExpiresAt, "1234"));

    [Fact]
    public void The_same_code_on_another_number_digests_differently() =>
        Assert.NotEqual(Codec.Digest(Phone, ExpiresAt, "1234"), Codec.Digest("+4587654321", ExpiresAt, "1234"));

    [Fact]
    public void The_same_code_with_another_expiry_digests_differently() =>
        Assert.NotEqual(Codec.Digest(Phone, ExpiresAt, "1234"), Codec.Digest(Phone, ExpiresAt.AddSeconds(1), "1234"));
}
