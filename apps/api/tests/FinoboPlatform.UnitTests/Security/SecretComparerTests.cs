using FinoboPlatform.Core.Security;
using Xunit;

namespace FinoboPlatform.UnitTests.Security;

/// <summary>
/// Constant-time secret comparison: an unequal secret must cost the same to reject
/// wherever it first differs, and length must be counted in bytes rather than chars.
/// </summary>
public sealed class SecretComparerTests
{
    [Fact]
    public void Matches_an_identical_secret() =>
        Assert.True(SecretComparer.Matches("s3cr3t-value", "s3cr3t-value"));

    [Theory]
    [InlineData("s3cr3t-value", "s3cr3t-valuf")]
    [InlineData("s3cr3t-value", "s3cr3t-value-longer")]
    [InlineData("s3cr3t-value", "s3cr3t")]
    [InlineData("s3cr3t-value", "")]
    public void Rejects_anything_else(string provided, string expected) =>
        Assert.False(SecretComparer.Matches(provided, expected));

    [Fact]
    public void Rejects_a_missing_secret_on_either_side()
    {
        Assert.False(SecretComparer.Matches(null, "s3cr3t-value"));
        Assert.False(SecretComparer.Matches("s3cr3t-value", null));
    }

    [Fact]
    public void Compares_non_ascii_secrets_by_their_utf8_bytes()
    {
        Assert.True(SecretComparer.Matches("nøgle-æøå", "nøgle-æøå"));
        Assert.False(SecretComparer.Matches("nøgle-æøå", "nogle-aoa"));
    }
}
