using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using FinoboPlatform.Core.Identity.Failures;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>
/// The tenant's native-authentication endpoints, scripted at the socket so the real clients
/// run. Anything it does not serve goes to the handler behind it.
/// </summary>
internal sealed class ScriptedNativeAuthentication(
    SyntheticTenant tenant,
    Guid accountId,
    string? username,
    HttpMessageHandler? next) : HttpMessageHandler
{
    /// <summary>The handle every step that leaves a flow open answers with.</summary>
    internal const string ContinuationToken = "scripted-continuation-token";

    /// <summary>The registration's code step, the one an attempt is charged for.</summary>
    internal const string SignUpContinueStep = "signup-continue";

    /// <summary>The registration's opening step.</summary>
    internal const string SignUpStartStep = "signup-start";

    /// <summary>The reset's opening step, where an unknown address is refused.</summary>
    internal const string ResetStartStep = "reset-start";

    /// <summary>The reset's code step, the one an attempt is charged for.</summary>
    internal const string ResetContinueStep = "reset-continue";

    /// <summary>The reset's password step.</summary>
    internal const string ResetSubmitStep = "reset-submit";

    /// <summary>The reset's completion poll.</summary>
    internal const string ResetPollStep = "reset-poll";

    /// <summary>The refresh token every issued session carries.</summary>
    internal const string IssuedRefreshToken = "scripted-refresh-token";

    /// <summary>How long an issued access token is said to last.</summary>
    internal const int IssuedLifetimeSeconds = 4272;

    private readonly List<string> _steps = [];

    private readonly List<string> _bodies = [];

    private int _codeSteps;

    /// <summary>Every native-authentication step it served, in order.</summary>
    internal IReadOnlyList<string> Steps => _steps;

    /// <summary>The step that fails — <c>initiate</c>, <c>challenge</c> or <c>token</c> — or null for none.</summary>
    internal string? FailsAt { get; set; }

    /// <summary>What the failing step answers with.</summary>
    internal HttpStatusCode FailureStatus { get; set; } = HttpStatusCode.BadRequest;

    /// <summary>The provider error code the failing step reports.</summary>
    internal string FailureCode { get; set; } = "invalid_grant";

    /// <summary>Set to answer a 2xx whose body carries no session at all.</summary>
    internal bool WithoutSession { get; set; }

    /// <summary>Set so the tenant cannot be reached at all.</summary>
    internal bool Unreachable { get; set; }

    /// <summary>Set so the registration's first code step asks for a credential before finishing.</summary>
    internal bool DemandsACredential { get; set; }

    /// <summary>Set so a refusal carries a fresh handle back.</summary>
    internal bool HandleOnRefusal { get; set; }

    /// <summary>What the reset's completion poll reports; only <c>succeeded</c> succeeds.</summary>
    internal string PollStatus { get; set; } = "succeeded";

    /// <summary>Every form body it received, url-encoded as the client sent it, in order.</summary>
    internal IReadOnlyList<string> Bodies => _bodies;

    /// <summary>The access token the last issued session carried.</summary>
    internal string? IssuedAccessToken { get; private set; }

    /// <summary>What an issued token carries as <c>preferred_username</c>; null mints a token without one.</summary>
    internal string? Username { get; set; } = username;

    /// <inheritdoc/>
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (StepOf(request) is not { } step)
        {
            return next is null
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : await new HttpMessageInvoker(next, disposeHandler: false)
                    .SendAsync(request, cancellationToken);
        }

        _steps.Add(step);
        _bodies.Add(request.Content is null
            ? string.Empty
            : await request.Content.ReadAsStringAsync(cancellationToken));

        if (Unreachable)
        {
            throw new HttpRequestException("The scripted tenant refused the connection.");
        }

        if (string.Equals(FailsAt, step, StringComparison.Ordinal))
        {
            return Answer(FailureStatus, Refusal());
        }

        // The tenant refuses to finish a registration on a code alone (D145).
        if (DemandsACredential && string.Equals(step, SignUpContinueStep, StringComparison.Ordinal)
            && _codeSteps++ == 0)
        {
            return Answer(
                HttpStatusCode.BadRequest,
                new JsonObject
                {
                    ["error"] = IdentityErrorCodes.CredentialRequired,
                    ["continuation_token"] = ContinuationToken,
                });
        }

        return Answer(HttpStatusCode.OK, Granted(step));
    }

    private JsonObject Refusal()
    {
        var body = new JsonObject { ["error"] = FailureCode };

        if (HandleOnRefusal)
        {
            body["continuation_token"] = ContinuationToken;
        }

        return body;
    }

    private JsonObject Granted(string step)
    {
        if (string.Equals(step, ResetPollStep, StringComparison.Ordinal))
        {
            return new JsonObject
            {
                ["status"] = PollStatus,
                ["continuation_token"] = ContinuationToken,
            };
        }

        if (!string.Equals(step, "token", StringComparison.Ordinal))
        {
            return new JsonObject { ["continuation_token"] = ContinuationToken };
        }

        if (WithoutSession)
        {
            return [];
        }

        IssuedAccessToken = tenant.Mint(accountId, Username);

        return new JsonObject
        {
            ["access_token"] = IssuedAccessToken,
            ["refresh_token"] = IssuedRefreshToken,
            ["expires_in"] = IssuedLifetimeSeconds,
            ["token_type"] = "Bearer",
        };
    }

    private static HttpResponseMessage Answer(HttpStatusCode status, JsonObject body) =>
        new(status)
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
        };

    private static string? StepOf(HttpRequestMessage request) =>
        request.RequestUri?.AbsolutePath is not { } path ? null
        : path.EndsWith("/oauth2/v2.0/initiate", StringComparison.Ordinal) ? "initiate"
        : path.EndsWith("/oauth2/v2.0/challenge", StringComparison.Ordinal) ? "challenge"
        : path.EndsWith("/oauth2/v2.0/token", StringComparison.Ordinal) ? "token"
        : path.EndsWith("/signup/v1.0/start", StringComparison.Ordinal) ? SignUpStartStep
        : path.EndsWith("/signup/v1.0/challenge", StringComparison.Ordinal) ? "signup-challenge"
        : path.EndsWith("/signup/v1.0/continue", StringComparison.Ordinal) ? SignUpContinueStep
        : path.EndsWith("/resetpassword/v1.0/start", StringComparison.Ordinal) ? ResetStartStep
        : path.EndsWith("/resetpassword/v1.0/challenge", StringComparison.Ordinal) ? "reset-challenge"
        : path.EndsWith("/resetpassword/v1.0/continue", StringComparison.Ordinal) ? ResetContinueStep
        : path.EndsWith("/resetpassword/v1.0/submit", StringComparison.Ordinal) ? ResetSubmitStep
        : path.EndsWith("/resetpassword/v1.0/poll_completion", StringComparison.Ordinal) ? ResetPollStep
        : null;
}
