using FinoboPlatform.Core.Auth.Callers;
using FinoboPlatform.Core.Auth.Proofs;
using FinoboPlatform.Core.Errors;
using Xunit;

namespace FinoboPlatform.UnitTests.Auth;

/// <summary>
/// The pre-account identity under <see cref="AuthContext"/>'s null-object rule: read before the
/// guard ran, it refuses.
/// </summary>
public sealed class PhoneVerifiedProofContextTests
{
    private static readonly PhoneVerifiedProof Proof =
        new("+4512345678", DateTimeOffset.UnixEpoch.AddSeconds(1_800));

    private static readonly PhoneVerifiedProof Forged =
        new("+4587654321", DateTimeOffset.UnixEpoch.AddSeconds(1_800));

    [Fact]
    public void Reading_the_proof_without_one_is_a_403()
    {
        var refused = Assert.Throws<ForbiddenException>(() => new PhoneVerifiedProofContext().Proof);

        Assert.Equal(403, refused.Status);
        Assert.Equal("Phone verification required", refused.Message);
    }

    [Fact]
    public void An_established_proof_is_readable()
    {
        var context = new PhoneVerifiedProofContext();

        context.Establish(Proof);

        Assert.Equal(Proof, context.Proof);
    }

    [Fact]
    public void Establishing_a_second_proof_is_refused()
    {
        var context = new PhoneVerifiedProofContext();
        context.Establish(Proof);

        Assert.Throws<InvalidOperationException>(() => context.Establish(Forged));
        Assert.Equal(Proof, context.Proof);
    }
}
