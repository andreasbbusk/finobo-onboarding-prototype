using System.Text.Json;
using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Core.Identity.Results;
using FinoboPlatform.Core.Identity.Sessions;
using FinoboPlatform.Infrastructure.Http;
using FinoboPlatform.Infrastructure.Identity.Payloads;

namespace FinoboPlatform.Infrastructure.Identity;

/// <summary>Sends native-authentication requests, so all three clients agree what an outage looks like.</summary>
internal sealed class NativeAuthenticationTransport(HttpClient http)
{
    /// <summary>The challenge types Learn requires on every request, <c>redirect</c> included.</summary>
    internal const string ChallengeTypes = "oob password redirect";

    // Statusless so the classifier escalates it; as a refusal it would read as a wrong password.
    /// <summary>A 2xx whose body carried no usable session or continuation token.</summary>
    internal static IdentityFailure Unreadable => new(Status: null, Code: null);

    /// <summary>Posts a form to <paramref name="path"/> and reads the answer.</summary>
    /// <param name="form">A <see langword="null"/> form is a step whose predecessor gave nothing to send.</param>
    /// <returns>The body, the refusal, or both — statusless where the tenant did not answer.</returns>
    internal async Task<NativeAuthenticationAnswer> PostAsync(
        string path,
        Dictionary<string, string>? form,
        CancellationToken cancellationToken)
    {
        if (form is null)
        {
            return new(Payload: null, Unreadable);
        }

        try
        {
            using var body = new FormUrlEncodedContent(form);
            using var response = await http.PostAsync(path, body, cancellationToken);
            var payload = await ReadAsync(response, cancellationToken);

            return response.IsSuccessStatusCode
                ? new(payload ?? new NativeAuthenticationPayload(), Failure: null)
                : new(payload, new IdentityFailure((int)response.StatusCode, payload?.Error));
        }
        catch (Exception failure) when (TransientHttpFailure.IsTransient(failure, cancellationToken))
        {
            return Unreachable(failure);
        }
    }

    /// <summary>The session a token answer carried.</summary>
    /// <returns>A statusless failure where the body held no readable session, so the classifier escalates it.</returns>
    internal static IdentityResult<IdentitySession> SessionOf(
        NativeAuthenticationPayload? payload,
        TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);

        if (payload is not { AccessToken: { Length: > 0 } access, RefreshToken: { Length: > 0 } refresh }
            || IssuedTokenAccount.Read(access) is not { } account)
        {
            return new(Value: null, Unreadable);
        }

        var expiresAt = payload.ExpiresIn is { } seconds
            ? clock.GetUtcNow().ToUnixTimeSeconds() + seconds
            : (long?)null;

        return new(new IdentitySession(account.AccountId, account.Username, access, refresh, expiresAt), Failure: null);
    }

    /// <summary>The handle the next call in a flow has to carry.</summary>
    /// <returns><see langword="null"/> where the answer carried none.</returns>
    internal static string? ContinuationOf(NativeAuthenticationPayload? payload) =>
        payload?.ContinuationToken is { Length: > 0 } token ? token : null;

    /// <summary>The body, or <see langword="null"/> where it was not the JSON the API documents.</summary>
    private static async Task<NativeAuthenticationPayload?> ReadAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        try
        {
            return JsonSerializer.Deserialize<NativeAuthenticationPayload>(body);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static NativeAuthenticationAnswer Unreachable(Exception failure) =>
        new(Payload: null, new IdentityFailure(null, null) { Cause = failure });
}
