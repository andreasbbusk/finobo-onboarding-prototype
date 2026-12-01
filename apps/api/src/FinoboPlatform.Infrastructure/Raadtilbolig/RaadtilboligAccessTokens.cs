using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FinoboPlatform.Core.Modules.Address.Provider;

namespace FinoboPlatform.Infrastructure.Raadtilbolig;

/// <summary>
/// The Cognito client-credentials token every Raadtilbolig call presents, held until shortly before
/// expiry. A singleton: autocomplete fires per keystroke, and a scoped holder would hit Cognito's limits.
/// </summary>
internal sealed class RaadtilboligAccessTokens(
    IHttpClientFactory clients,
    RaadtilboligOptions options,
    TimeProvider clock) : IDisposable
{
    /// <summary>The name of the client this fetches through.</summary>
    internal const string ClientName = "raadtilbolig-cognito";

    private readonly SemaphoreSlim _gate = new(1, 1);

    private CachedToken? _cached;

    /// <summary>A bearer token that will still be accepted when it arrives.</summary>
    /// <exception cref="RaadtilboligException">Not configured, or Cognito issued none.</exception>
    internal async Task<string> GetAsync(CancellationToken cancellationToken)
    {
        if (Live() is { } cached)
        {
            return cached;
        }

        await _gate.WaitAsync(cancellationToken);

        try
        {
            // Re-read inside the gate: the caller that held it may have stored a token meanwhile, and a second
            // fetch is the cost this class exists to avoid.
            return Live() ?? await FetchAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Releases the fetch gate.</summary>
    public void Dispose() => _gate.Dispose();

    private string? Live() =>
        _cached is { } token && token.ExpiresAt > clock.GetUtcNow() + options.TokenExpirySkew
            ? token.Value
            : null;

    private async Task<string> FetchAsync(CancellationToken cancellationToken)
    {
        var issued = await RequestAsync(cancellationToken);
        var lifetime = issued.ExpiresIn is { } seconds && seconds > 0
            ? TimeSpan.FromSeconds(seconds)
            : options.DefaultTokenLifetime;

        _cached = new CachedToken(issued.AccessToken!, clock.GetUtcNow() + lifetime);

        return issued.AccessToken!;
    }

    // Credentials in the form body, not a Basic header. Cognito accepts either, depending on the app
    // client; this choice has no recorded reason, and changing it needs the pool's configuration checked.
    private async Task<CognitoToken> RequestAsync(CancellationToken cancellationToken)
    {
        if (!options.IsConfigured)
        {
            throw new RaadtilboligException(AddressProviderFailureKind.NotConfigured);
        }

        using var content = new FormUrlEncodedContent(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = options.CognitoClientId!,
            ["client_secret"] = options.CognitoClientSecret!,
        });

        using var response = await SendAsync(content, cancellationToken);

        return response.IsSuccessStatusCode
            ? await ReadAsync(response, cancellationToken)
            : throw new RaadtilboligException(
                AddressProviderFailureKind.Http,
                (int)response.StatusCode);
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpContent content,
        CancellationToken cancellationToken)
    {
        var client = clients.CreateClient(ClientName);

        try
        {
            return await client
                .PostAsync(options.CognitoTokenUrl, content, cancellationToken);
        }
        catch (Exception failure) when (RaadtilboligTransportFailure.IsTransport(failure, cancellationToken))
        {
            throw RaadtilboligTransportFailure.AsException(failure);
        }
    }

    // An unreadable body and a readable one carrying no token are different kinds: the
    // first says Cognito is not answering JSON at all, the second that its contract moved.
    private static async Task<CognitoToken> ReadAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        CognitoToken? issued;

        try
        {
            issued = await response.Content
                .ReadFromJsonAsync<CognitoToken>(cancellationToken);
        }
        catch (JsonException failure)
        {
            throw new RaadtilboligException(AddressProviderFailureKind.InvalidBody, innerException: failure);
        }

        return issued is { AccessToken.Length: > 0 }
            ? issued
            : throw new RaadtilboligException(AddressProviderFailureKind.UnexpectedShape);
    }

    /// <param name="ExpiresIn">Its lifetime in seconds. Cognito may omit it.</param>
    private sealed record CognitoToken(
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("expires_in")] int? ExpiresIn);

    private sealed record CachedToken(string Value, DateTimeOffset ExpiresAt);
}
