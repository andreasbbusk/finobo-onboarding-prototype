using FinoboPlatform.Infrastructure.Http;

namespace FinoboPlatform.Infrastructure.Identity;

/// <summary>
/// Marks a Graph call to one account with its path template, since the path carries the customer's account id.
/// See <c>docs/api/shared/telemetry/sentry/traces.md</c>.
/// </summary>
internal sealed class AccountPathTemplateHandler : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri?.AbsolutePath.Split('/') is ["", var version, "users", _, .. var rest])
        {
            UrlTemplate.Set(request, string.Join('/', ["", version, "users", "{id}", .. rest]));
        }

        return base.SendAsync(request, cancellationToken);
    }
}
