using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using FinoboPlatform.Core.Modules.Address.Provider;
using FinoboPlatform.Infrastructure.Http;

namespace FinoboPlatform.Infrastructure.Raadtilbolig;

/// <summary>
/// Builds, sends and reads one Raadtilbolig call. An unaddressable path is refused before the socket
/// opens, and only a <see cref="RaadtilboligException"/> leaves here.
/// </summary>
internal sealed partial class RaadtilboligTransport(
    IHttpClientFactory clients,
    RaadtilboligAccessTokens tokens,
    RaadtilboligOptions options,
    TimeProvider clock)
{
    /// <summary>The name of the client this sends through, which also names its log category.</summary>
    internal const string ClientName = nameof(RaadtilboligTransport);

    /// <summary>A path segment of nothing but dots, which no URL can carry.</summary>
    private static readonly System.Text.RegularExpressions.Regex DotSegment = DotOnly();

    private static readonly JsonSerializerOptions PayloadOptions = new(JsonSerializerDefaults.Web);

    // A POST answer binds with nullable annotations respected, so a null its payload rules out is shape drift rather
    // than a null reference further on. The GET payloads keep the nulls their mappers check for.
    private static readonly JsonSerializerOptions NullCheckedPayloadOptions =
        new(PayloadOptions) { RespectNullableAnnotations = true };

    /// <summary>
    /// GET <paramref name="path"/>/<paramref name="value"/>, bearing a live token,
    /// and binds a 2xx body.
    /// </summary>
    /// <param name="valueName">What the value is, such as <c>query</c>, which its trace shows in its place.</param>
    /// <returns>The payload, or <see langword="null"/> where the provider answered 404.</returns>
    /// <exception cref="RaadtilboligException">Empty or dot-only segment, a transport failure, a non-2xx, or unreadable JSON.</exception>
    internal async Task<TPayload?> GetAsync<TPayload>(
        string path,
        string value,
        string valueName,
        CancellationToken cancellationToken)
        where TPayload : class
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{path}/{PathSegment(value)}");
        UrlTemplate.Set(request, options.BaseAddress, $"{path}/{{{valueName}}}");

        return await ExchangeAsync<TPayload>(request, PayloadOptions, cancellationToken);
    }

    /// <summary>
    /// POST <paramref name="body"/> as JSON to <paramref name="path"/>, bearing a live token, and binds a 2xx body.
    /// </summary>
    /// <exception cref="RaadtilboligException">A transport failure, a non-2xx, or unreadable JSON.</exception>
    internal async Task<TPayload> PostAsync<TBody, TPayload>(
        string path,
        TBody body,
        CancellationToken cancellationToken)
        where TPayload : class
    {
        // A string body states its length, so the request is not sent chunked to a gateway never tried that way.
        var json = JsonSerializer.Serialize(body, PayloadOptions);
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };

        // Only a lookup reads 404 as "no such thing"; to a POST it is a refusal like any other status.
        return await ExchangeAsync<TPayload>(request, NullCheckedPayloadOptions, cancellationToken)
            ?? throw new RaadtilboligException(AddressProviderFailureKind.Http, (int)HttpStatusCode.NotFound);
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^\.+$")]
    private static partial System.Text.RegularExpressions.Regex DotOnly();

    // One deadline over the token fetch and the call, so a slow token cannot push the answer past TotalTimeout.
    // A cancellation the caller asked for propagates; this deadline is a timeout.
    private async Task<TPayload?> ExchangeAsync<TPayload>(
        HttpRequestMessage request,
        JsonSerializerOptions payloadOptions,
        CancellationToken cancellationToken)
        where TPayload : class
    {
        using var deadline = new CancellationTokenSource(options.TotalTimeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);

        try
        {
            return await AnswerAsync<TPayload>(request, payloadOptions, linked.Token);
        }
        catch (Exception failure) when (RaadtilboligTransportFailure.IsTransport(failure, cancellationToken))
        {
            throw RaadtilboligTransportFailure.AsException(failure);
        }
    }

    // Send and body read share the try above: a socket can fail mid-stream, and that has to leave as the
    // same kind as one that never opened.
    private async Task<TPayload?> AnswerAsync<TPayload>(
        HttpRequestMessage request,
        JsonSerializerOptions payloadOptions,
        CancellationToken cancellationToken)
        where TPayload : class
    {
        using var response = await SendAsync(request, cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        RequireSuccess(response);

        return await ReadAsync<TPayload>(response, payloadOptions, cancellationToken);
    }

    // A client from the factory per call, so this singleton still follows the factory's handler rotation.
    private async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var token = await tokens.GetAsync(cancellationToken);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return await clients.CreateClient(ClientName).SendAsync(request, cancellationToken);
    }

    // Parse and bind apart, though both throw JsonException: non-JSON means the provider answers something
    // else, often a gateway page, while unbindable JSON means its schema moved.
    private static async Task<TPayload> ReadAsync<TPayload>(
        HttpResponseMessage response,
        JsonSerializerOptions payloadOptions,
        CancellationToken cancellationToken)
        where TPayload : class
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        JsonDocument parsed;
        try
        {
            parsed = JsonDocument.Parse(body);
        }
        catch (JsonException failure)
        {
            throw new RaadtilboligException(AddressProviderFailureKind.InvalidBody, innerException: failure);
        }

        using (parsed)
        {
            return Bind<TPayload>(parsed, payloadOptions);
        }
    }

    private static TPayload Bind<TPayload>(JsonDocument parsed, JsonSerializerOptions payloadOptions)
        where TPayload : class
    {
        try
        {
            return parsed.RootElement.Deserialize<TPayload>(payloadOptions)
                ?? throw new RaadtilboligException(AddressProviderFailureKind.UnexpectedShape);
        }
        catch (JsonException drift)
        {
            throw new RaadtilboligException(
                AddressProviderFailureKind.UnexpectedShape,
                issues: [IssuePath(drift)],
                innerException: drift);
        }
    }

    /// <summary>One <c>path:code</c> pair for a payload whose shape moved.</summary>
    // The path says which field moved and has to stay PII-free: `$[0].address.slug` becomes
    // `0.address.slug`, root `(root)`. Always invalid_type, as the deserializer reports no code.
    private static string IssuePath(JsonException drift)
    {
        var path = (drift.Path ?? string.Empty)
            .TrimStart('$')
            .Replace("[", ".", StringComparison.Ordinal)
            .Replace("]", string.Empty, StringComparison.Ordinal)
            .Trim('.');

        return $"{(path.Length == 0 ? "(root)" : path)}:invalid_type";
    }

    // Refused before the token fetch and the socket: an empty or dot-only segment would address the
    // provider's root.
    private static string PathSegment(string value)
    {
        var trimmed = value.Trim();

        return trimmed.Length == 0 || DotSegment.IsMatch(trimmed)
            ? throw new RaadtilboligException(AddressProviderFailureKind.NotFound)
            : Uri.EscapeDataString(trimmed);
    }

    private static void RequireSuccess(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw new RaadtilboligException(AddressProviderFailureKind.Http, (int)response.StatusCode);
        }
    }
}
