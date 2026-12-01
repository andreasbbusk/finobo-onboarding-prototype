using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using FinoboPlatform.Infrastructure.Http;
using Microsoft.Extensions.Logging;

namespace FinoboPlatform.Infrastructure.HubSpot;

/// <summary>
/// Lets a call through only once HubSpot confirms the token belongs to <c>HubSpot:PortalId</c>; fails closed otherwise.
/// </summary>
internal sealed partial class HubSpotPortalGuard : DelegatingHandler
{
    /// <summary>The account-info call that names the token's portal. Needs the <c>oauth</c> scope.</summary>
    internal const string AccountDetailsPath = "account-info/2026-03/details";

    private const string AccountDetailsOperation = "account-info";

    private static readonly JsonSerializerOptions PayloadOptions = new(JsonSerializerDefaults.Web);

    private readonly HubSpotAccountPortal _portal;

    private readonly HubSpotOptions _options;

    // A field rather than a captured primary-constructor parameter, because the
    // LoggerMessage source generator resolves the logger by looking for one.
    private readonly ILogger<HubSpotPortalGuard> _logger;

    /// <summary>Creates the guard over the process-wide answer.</summary>
    public HubSpotPortalGuard(HubSpotAccountPortal portal, HubSpotOptions options, ILogger<HubSpotPortalGuard> logger)
    {
        _portal = portal;
        _options = options;
        _logger = logger;
    }

    /// <summary>Sends <paramref name="request"/> once the portal is confirmed.</summary>
    /// <exception cref="HubSpotException">The portal is another one, or could not be confirmed.</exception>
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        await RequireConfiguredPortalAsync(request, cancellationToken);

        return await base.SendAsync(request, cancellationToken);
    }

    private async Task RequireConfiguredPortalAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        // Trimmed, so whitespace around a configured id is not a mismatch.
        if (_options.PortalId?.Trim() is not { Length: > 0 } configured)
        {
            throw Refused(request, HubSpotFailureKind.PortalUnverified);
        }

        var portalId = await _portal.GetAsync(token => ReadPortalIdAsync(request, token), cancellationToken);

        if (!string.Equals(portalId, configured, StringComparison.Ordinal))
        {
            throw Refused(request, HubSpotFailureKind.PortalMismatch);
        }
    }

    // Through the rest of the pipeline, so the check gets a GET's retry and attempt timeout, inside the
    // deadline of the call it guards.
    private async Task<string> ReadPortalIdAsync(HttpRequestMessage guarded, CancellationToken cancellationToken)
    {
        using var request = AccountDetailsRequest(guarded);
        using var response = await base.SendAsync(request, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw Refused(
                guarded,
                HubSpotFailureKind.PortalUnverified,
                (int)response.StatusCode,
                await HubSpotErrorCategory.ReadAsync(response, cancellationToken));
        }

        using var body = await HubSpotBoundedBody.ReadAsync(response, cancellationToken)
            ?? throw Refused(guarded, HubSpotFailureKind.InvalidBody, (int)response.StatusCode);

        return await ReadAsync(body, cancellationToken) is { PortalId: { } portalId }
            ? portalId.ToString(CultureInfo.InvariantCulture)
            : throw Refused(guarded, HubSpotFailureKind.PortalUnverified, (int)response.StatusCode);
    }

    // Relative to the API root as every call is, so a root with a path keeps it. The credential is the one
    // HttpClient already stamped on the guarded call, rather than a second copy of the token.
    private HttpRequestMessage AccountDetailsRequest(HttpRequestMessage guarded)
    {
        var root = HttpClientAddress.WithTrailingSlash(_options.BaseAddress);
        var request = new HttpRequestMessage(HttpMethod.Get, new Uri(root, AccountDetailsPath));

        request.Headers.Authorization = guarded.Headers.Authorization;
        HubSpotMessageOptions.Attach(
            request,
            new HubSpotRequest(AccountDetailsOperation, HttpMethod.Get, AccountDetailsPath));

        return request;
    }

    private static async Task<AccountDetails?> ReadAsync(MemoryStream body, CancellationToken cancellationToken)
    {
        try
        {
            return await JsonSerializer.DeserializeAsync<AccountDetails>(body, PayloadOptions, cancellationToken);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Named for the refused call, not the account-info call that decided it.
    private HubSpotException Refused(
        HttpRequestMessage guarded,
        HubSpotFailureKind kind,
        int? status = null,
        string? category = null)
    {
        var operation = HubSpotMessageOptions.OperationOf(guarded);
        LogRefused(operation, kind, status, category);

        return new HubSpotException(operation, kind, status, category);
    }

    // Operation, kind, status and category only: the portal the token really belongs to is another
    // environment's identifier, and this line reaches Sentry as breadcrumb text.
    [LoggerMessage(
        EventId = 60,
        Level = LogLevel.Error,
        Message = "HubSpot portal check refused {Operation} {Kind} {Status} {Category}")]
    private partial void LogRefused(string operation, HubSpotFailureKind kind, int? status, string? category);

    /// <param name="PortalId">HubSpot documents it as an integer.</param>
    private sealed record AccountDetails([property: JsonPropertyName("portalId")] long? PortalId);
}
