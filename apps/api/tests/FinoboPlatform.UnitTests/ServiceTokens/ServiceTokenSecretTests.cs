using System.Text.RegularExpressions;
using FinoboPlatform.Core.ServiceTokens;
using Xunit;

namespace FinoboPlatform.UnitTests.ServiceTokens;

/// <summary>
/// How a service-token secret is drawn and hashed: 256 bits of URL-safe randomness and a stable
/// 64-character hex digest.
/// </summary>
public sealed partial class ServiceTokenSecretTests
{
    /// <summary>
    /// The plaintext the schema runner's development seed provisions, and
    /// what Bruno and the e2e suite present.
    /// </summary>
    private const string SeededLocalDevToken = "test-service-token";

    /// <summary>
    /// The seed script's precomputed digest of that plaintext, frozen here: a hasher that stops
    /// producing it makes every seeded token's 401 look like a guard bug.
    /// </summary>
    private const string SeededLocalDevHash =
        "a954fc0f2f00bb3a8a29a4556649ac783d8f79c67c421e4b6b75975d2f715c22";

    [Fact]
    public void Matches_the_hash_seeded_for_the_local_dev_token()
    {
        Assert.Equal(SeededLocalDevHash, ServiceTokenSecret.Hash(SeededLocalDevToken));
    }

    [Fact]
    public void Is_stable_and_64_lower_case_hex_characters()
    {
        Assert.Equal(ServiceTokenSecret.Hash("abc"), ServiceTokenSecret.Hash("abc"));
        Assert.Matches(HexDigest(), ServiceTokenSecret.Hash("abc"));
    }

    [Fact]
    public void Separates_tokens_differing_by_one_character()
    {
        Assert.NotEqual(ServiceTokenSecret.Hash("token-a"), ServiceTokenSecret.Hash("token-b"));
    }

    [Fact]
    public void Generates_a_distinct_256_bit_url_safe_secret_each_call()
    {
        var tokens = Enumerable.Range(0, 50).Select(_ => ServiceTokenSecret.Generate()).ToList();

        Assert.NotEmpty(tokens);
        Assert.Equal(tokens.Count, tokens.Distinct(StringComparer.Ordinal).Count());
        Assert.All(tokens, token => Assert.Matches(UrlSafeSecret(), token));
    }

    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex HexDigest();

    [GeneratedRegex("^[A-Za-z0-9_-]{43}$")]
    private static partial Regex UrlSafeSecret();
}
