using System.Text;
using System.Text.Json;
using FinoboPlatform.Infrastructure.Http;

namespace FinoboPlatform.Infrastructure.HubSpot;

/// <summary>Sends one HubSpot call and reads its answer; only a <see cref="HubSpotException"/> leaves here.</summary>
public sealed class HubSpotTransport(HttpClient http, TimeProvider clock)
{
    private const string JsonMediaType = "application/json";

    private static readonly JsonSerializerOptions PayloadOptions = new(JsonSerializerDefaults.Web);

    /// <summary>Sends <paramref name="request"/> and binds the 2xx body.</summary>
    /// <exception cref="HubSpotException">No answer, a non-2xx, or a body that does not bind.</exception>
    public Task<TResponse> SendAsync<TResponse>(HubSpotRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return AttemptAsync(
            request,
            async token =>
            {
                using var response = await ExchangeAsync(request, token);

                return await ReadAsync<TResponse>(request, response, token);
            },
            cancellationToken);
    }

    /// <summary>Sends <paramref name="request"/> where only success matters, such as a <c>204</c>.</summary>
    /// <exception cref="HubSpotException">No answer, or a non-2xx.</exception>
    public async Task SendAsync(HubSpotRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var response = await AttemptAsync(request, token => ExchangeAsync(request, token), cancellationToken);
        response.Dispose();
    }

    // Send and body read share one try: a socket can fail mid-body, and that leaves as the same kind
    // as one that never opened. A cancellation the caller asked for propagates; the call's own deadline is a timeout.
    private async Task<TResult> AttemptAsync<TResult>(
        HubSpotRequest request,
        Func<CancellationToken, Task<TResult>> call,
        CancellationToken cancellationToken)
    {
        using var deadline = new CancellationTokenSource(request.Timeout ?? Timeout.InfiniteTimeSpan, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);

        try
        {
            return await call(linked.Token);
        }
        catch (HttpRequestException oversized) when (oversized.HttpRequestError == HttpRequestError.ConfigurationLimitExceeded)
        {
            // HttpClient stops buffering at MaxResponseBytes; a body that large is no answer, and asking again won't shrink it.
            throw new HubSpotException(request.Operation, HubSpotFailureKind.InvalidBody, innerException: oversized);
        }
        catch (Exception failure) when (TransientHttpFailure.IsTransient(failure, cancellationToken))
        {
            throw new HubSpotException(
                request.Operation,
                TransientHttpFailure.IsTimeout(failure) ? HubSpotFailureKind.Timeout : HubSpotFailureKind.Network,
                innerException: failure);
        }
    }

    private async Task<HttpResponseMessage> ExchangeAsync(HubSpotRequest request, CancellationToken cancellationToken)
    {
        using var message = Message(request);
        var response = await http.SendAsync(message, cancellationToken);

        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        using (response)
        {
            var category = await HubSpotErrorCategory.ReadAsync(response, cancellationToken);

            throw new HubSpotException(request.Operation, HubSpotFailureKind.Http, (int)response.StatusCode, category);
        }
    }

    // Resolved here rather than by HttpClient, so a path that would carry the bearer token off
    // HubSpot's host is refused before the socket opens.
    private HttpRequestMessage Message(HubSpotRequest request)
    {
        var root = http.BaseAddress ?? throw new InvalidOperationException("The HubSpot client has no base address.");
        var target = new Uri(root, request.Path);

        if (!root.IsBaseOf(target))
        {
            throw new ArgumentException($"The {request.Operation} path leaves the HubSpot API root.", nameof(request));
        }

        var message = new HttpRequestMessage(request.Method, target);
        if (request.Body is { } body)
        {
            // Buffered rather than streamed, so a retry resends the same bytes with a known length.
            message.Content = new StringContent(
                JsonSerializer.Serialize(body, body.GetType(), PayloadOptions),
                Encoding.UTF8,
                JsonMediaType);
        }

        HubSpotMessageOptions.Attach(message, request);
        if (request.PathTemplate is { } template)
        {
            UrlTemplate.Set(message, root, template);
        }

        return message;
    }

    private static async Task<TResponse> ReadAsync<TResponse>(
        HubSpotRequest request,
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        // UTF-8 bytes rather than a string, so a bogus charset header cannot throw past the transport.
        await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);

        try
        {
            return await JsonSerializer.DeserializeAsync<TResponse>(body, PayloadOptions, cancellationToken)
                ?? throw InvalidBody(request, response);
        }
        catch (JsonException drift)
        {
            throw InvalidBody(request, response, drift);
        }
    }

    private static HubSpotException InvalidBody(
        HubSpotRequest request,
        HttpResponseMessage response,
        JsonException? drift = null) =>
        new(request.Operation, HubSpotFailureKind.InvalidBody, (int)response.StatusCode, innerException: drift);
}
