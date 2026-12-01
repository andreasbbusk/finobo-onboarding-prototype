using System.Text.Json;
using FinoboPlatform.ContractTests.Support;
using FinoboPlatform.Core.Auth.Proofs;
using FinoboPlatform.Core.Modules.Otp;
using Xunit;

namespace FinoboPlatform.ContractTests.Auth;

/// <summary>
/// The onboarding proof chain against frozen vectors minted by <c>node:crypto</c>, which a Node
/// suite reads too, so both runtimes provably accept each other's bytes. Never recompute a vector
/// to make a test pass: a mismatch is a finding about the chain.
/// </summary>
public sealed class OnboardingProofVectorTests
{
    private static readonly JsonElement Vectors = JsonDocument
        .Parse(RepositorySources.Read(RepositorySources.OnboardingProofVectors))
        .RootElement;

    private static readonly OnboardingProofCodec Codec = new(Secret);

    private static string Secret => Vectors.GetProperty("secret").GetString()!;

    public static TheoryData<int> Encodings => Indices("encode");

    public static TheoryData<int> Rejections => Indices("reject");

    [Theory]
    [MemberData(nameof(Encodings))]
    public void Signs_the_same_bytes_node_signs(int index)
    {
        var vector = Vector("encode", index);
        var minted = Mint(vector);

        Assert.Equal(Payload(vector.GetProperty("token").GetString()!), Payload(minted));
        Assert.Equal(vector.GetProperty("token").GetString(), minted);
    }

    [Theory]
    [MemberData(nameof(Encodings))]
    public void Reads_what_node_minted(int index)
    {
        var vector = Vector("encode", index);
        var token = vector.GetProperty("token").GetString()!;
        var phone = vector.GetProperty("phone").GetString();
        var expiresAt = DateTimeOffset.FromUnixTimeSeconds(vector.GetProperty("exp").GetInt64());

        if (IsChallenge(vector))
        {
            var challenge = Codec.ReadChallenge(token);

            Assert.NotNull(challenge);
            Assert.Equal(phone, challenge.Phone);
            Assert.Equal(vector.GetProperty("codeHash").GetString(), challenge.CodeHash);
            Assert.Equal(expiresAt, challenge.ExpiresAt);
        }
        else
        {
            var proof = Codec.ReadProof(token);

            Assert.NotNull(proof);
            Assert.Equal(phone, proof.Phone);
            Assert.Equal(expiresAt, proof.ExpiresAt);
        }
    }

    [Theory]
    [MemberData(nameof(Rejections))]
    public void Refuses_what_node_marks_unacceptable(int index)
    {
        var vector = Vector("reject", index);
        var token = vector.GetProperty("token").GetString()!;

        if (IsChallenge(vector))
        {
            Assert.Null(Codec.ReadChallenge(token));
        }
        else
        {
            Assert.Null(Codec.ReadProof(token));
        }
    }

    [Fact]
    public void Refuses_a_token_signed_with_another_secret()
    {
        var token = Vector("encode", 1).GetProperty("token").GetString()!;

        Assert.NotNull(Codec.ReadProof(token));
        Assert.Null(new OnboardingProofCodec($"{Secret}-elsewhere").ReadProof(token));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Refuses_to_be_built_without_a_secret(string secret) =>
        Assert.Throws<ArgumentException>(() => new OnboardingProofCodec(secret));

    private static string Mint(JsonElement vector)
    {
        var phone = vector.GetProperty("phone").GetString()!;
        var expiresAt = DateTimeOffset.FromUnixTimeSeconds(vector.GetProperty("exp").GetInt64());

        return IsChallenge(vector)
            ? Codec.Write(new OtpChallenge(phone, vector.GetProperty("codeHash").GetString()!, expiresAt))
            : Codec.Write(new PhoneVerifiedProof(phone, expiresAt));
    }

    private static bool IsChallenge(JsonElement vector) =>
        vector.GetProperty("kind").GetString() == "otp_challenge";

    private static string Payload(string token) => token[..token.LastIndexOf('.')];

    private static JsonElement Vector(string set, int index) => Vectors.GetProperty(set)[index];

    private static TheoryData<int> Indices(string set)
    {
        var indices = new TheoryData<int>();

        for (var index = 0; index < Vectors.GetProperty(set).GetArrayLength(); index++)
        {
            indices.Add(index);
        }

        return indices;
    }
}
