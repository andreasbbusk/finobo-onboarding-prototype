using System.Buffers;
using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using FinoboPlatform.Core.Auth.Interfaces;
using FinoboPlatform.Core.Modules.Otp;
using FinoboPlatform.Core.Modules.Otp.Interfaces;
using FinoboPlatform.Core.Security;

namespace FinoboPlatform.Core.Auth.Proofs;

/// <summary>
/// The HMAC chain both onboarding tokens ride on: <c>payload + "." + base64url(HMAC-SHA256(secret, payload))</c>.
/// <c>onboarding-proof.vectors.json</c> pins every byte against what <c>apps/web</c> signs. See
/// <c>docs/api/shared/proof-chain.md</c>.
/// </summary>
public sealed class OnboardingProofCodec
    : IOtpChallengeCodec, IPhoneVerifiedProofReader, IPhoneVerifiedProofWriter
{
    /// <summary>Split on the <b>last</b> one, never the first.</summary>
    private const char Separator = '.';

    // A wire contract with apps/web, public so PhoneGuardTests can pin it: a rename on either side
    // fails no build, and every token then reads as forged.
    /// <summary>What a challenge token declares itself to be.</summary>
    public const string ChallengePurpose = "otp_challenge";

    /// <summary>What a phone-verified token declares itself to be.</summary>
    public const string VerifiedPurpose = "phone_verified";

    // Relaxed escaping, because JSON.stringify escapes none of what the default encoder does: stricter
    // escaping signs different bytes and the two runtimes reject each other's tokens.
    private static readonly JsonWriterOptions PayloadFormat =
        new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, Indented = false };

    private readonly byte[] _secret;

    /// <summary>Binds the codec to the shared secret.</summary>
    /// <param name="secret">The value bound from <c>OnboardingProof:Secret</c>.</param>
    /// <exception cref="ArgumentException"><paramref name="secret"/> is empty.</exception>
    public OnboardingProofCodec(string secret)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(secret);

        _secret = Encoding.UTF8.GetBytes(secret);
    }

    // Keyed, because the caller holds the challenge and could reverse a plain hash of a few digits. Bound
    // to phone and exp, because a caller collects code-digest pairs on their own phone: a digest of the
    // code alone is a lookup table for every other number. The prefix keeps it from passing as a signature.
    /// <inheritdoc />
    public string Digest(string phone, DateTimeOffset expiresAt, string code) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(
            _secret,
            Encoding.UTF8.GetBytes(string.Create(
                CultureInfo.InvariantCulture,
                $"{ChallengePurpose}:{phone}:{expiresAt.ToUnixTimeSeconds()}:{code}"))));

    /// <inheritdoc />
    public string Write(OtpChallenge challenge)
    {
        ArgumentNullException.ThrowIfNull(challenge);

        return Sign(Payload(challenge.Phone, challenge.CodeHash, challenge.ExpiresAt, ChallengePurpose));
    }

    /// <inheritdoc />
    public string Write(PhoneVerifiedProof proof)
    {
        ArgumentNullException.ThrowIfNull(proof);

        return Sign(Payload(proof.Phone, codeHash: null, proof.ExpiresAt, VerifiedPurpose));
    }

    /// <summary>
    /// Reads the challenge a token carries. Named rather than <c>Read</c>, because the
    /// phone-verified reader needs the same name and a different return type.
    /// </summary>
    /// <returns>The challenge, or <see langword="null"/> when the token does not verify as one.</returns>
    public OtpChallenge? ReadChallenge(string token)
    {
        if (Verified(token) is not { } payload
            || PayloadDeclaring(payload, ChallengePurpose) is not { } fields)
        {
            return null;
        }

        return fields.TryGetProperty("codeHash", out var codeHash)
            && codeHash.ValueKind == JsonValueKind.String
            && Phone(fields) is { } phone
            && Expiry(fields) is { } expiresAt
                ? new OtpChallenge(phone, codeHash.GetString()!, expiresAt)
                : null;
    }

    /// <summary>Reads the proof a token carries.</summary>
    /// <returns>The proof, or <see langword="null"/> when the token does not verify as one.</returns>
    public PhoneVerifiedProof? ReadProof(string token)
    {
        if (Verified(token) is not { } payload
            || PayloadDeclaring(payload, VerifiedPurpose) is not { } fields)
        {
            return null;
        }

        return Phone(fields) is { } phone && Expiry(fields) is { } expiresAt
            ? new PhoneVerifiedProof(phone, expiresAt)
            : null;
    }

    /// <inheritdoc />
    OtpChallenge? IOtpChallengeCodec.Read(string token) => ReadChallenge(token);

    /// <inheritdoc />
    PhoneVerifiedProof? IPhoneVerifiedProofReader.Read(string token) => ReadProof(token);

    // The key order is the contract, and one method serves both payloads so a mutation
    // cannot reorder one copy and leave the other looking pinned.
    /// <summary>The signed bytes: <c>phone</c>, <c>codeHash</c> if present, <c>exp</c>, <c>purpose</c>.</summary>
    private static string Payload(
        string phone,
        string? codeHash,
        DateTimeOffset expiresAt,
        string purpose)
    {
        var buffer = new ArrayBufferWriter<byte>();

        using (var json = new Utf8JsonWriter(buffer, PayloadFormat))
        {
            json.WriteStartObject();
            json.WriteString("phone", phone);

            if (codeHash is not null)
            {
                json.WriteString("codeHash", codeHash);
            }

            json.WriteNumber("exp", expiresAt.ToUnixTimeSeconds());
            json.WriteString("purpose", purpose);
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    // Without the purpose check a challenge token, which the caller holds legitimately, would pass as
    // phone-verified and the OTP step could be skipped.
    private static JsonElement? PayloadDeclaring(string payload, string purpose)
    {
        JsonElement fields;

        try
        {
            using var parsed = JsonDocument.Parse(payload);
            fields = parsed.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }

        return fields.ValueKind == JsonValueKind.Object
            && fields.TryGetProperty("purpose", out var declared)
            && declared.ValueKind == JsonValueKind.String
            && string.Equals(declared.GetString(), purpose, StringComparison.Ordinal)
                ? fields
                : null;
    }

    private static string? Phone(JsonElement fields) =>
        fields.TryGetProperty("phone", out var phone) && phone.ValueKind == JsonValueKind.String
            ? phone.GetString()
            : null;

    // A double because the contract says z.number(), converted via milliseconds so a fraction
    // survives. The accepted range is a strict subset of the web's, which fails closed (proof-chain.md).
    /// <summary><c>exp</c> as a moment, or <see langword="null"/> when it is not a usable number.</summary>
    private static DateTimeOffset? Expiry(JsonElement fields)
    {
        if (!fields.TryGetProperty("exp", out var exp)
            || exp.ValueKind != JsonValueKind.Number
            || !exp.TryGetDouble(out var seconds)
            || !double.IsFinite(seconds))
        {
            return null;
        }

        var milliseconds = seconds * 1000;

        return milliseconds
            is >= -62_135_596_800_000d
            and <= 253_402_300_799_999d
                ? DateTimeOffset.FromUnixTimeMilliseconds((long)milliseconds)
                : null;
    }

    private string Sign(string payload) => $"{payload}{Separator}{Signature(payload)}";

    // LastIndexOf, not IndexOf: no real payload can carry a separator, but the rule has
    // to hold against hostile input and against a payload field added later.
    /// <summary>The payload of a token, if the signature it carries is the one this secret produces.</summary>
    private string? Verified(string token)
    {
        var separator = token?.LastIndexOf(Separator) ?? -1;

        if (token is null || separator <= 0)
        {
            return null;
        }

        var payload = token[..separator];

        return SecretComparer.Matches(token[(separator + 1)..], Signature(payload)) ? payload : null;
    }

    /// <summary>Unpadded base64url, which is what <c>digest('base64url')</c> emits.</summary>
    private string Signature(string payload) =>
        Base64Url.EncodeToString(HMACSHA256.HashData(_secret, Encoding.UTF8.GetBytes(payload)));
}
