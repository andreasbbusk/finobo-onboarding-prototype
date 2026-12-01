using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using FinoboPlatform.Core.Identity.Failures;
using FinoboPlatform.Infrastructure.Identity;
using FinoboPlatform.UnitTests.Support.Doubles;

namespace FinoboPlatform.UnitTests.Support.Hosts;

/// <summary>Answers the tenant's native-authentication endpoints in place of the socket, recording each path and form body.</summary>
internal sealed class NativeAuthenticationStub : IDisposable
{
    /// <summary>The API registration the requested scope hangs off.</summary>
    internal const string ApiClientId = "7f8ceb95-16e8-45b3-9328-e78980664fe6";

    /// <summary>The public client the API acts as.</summary>
    internal const string NativeClientId = "07f4d424-3dd5-48ca-ba7b-61ef2764fa3a";

    /// <summary>The handle every step that leaves a flow open answers with.</summary>
    internal const string ContinuationToken = "stubbed-continuation-token";

    private readonly List<string> _paths = [];

    private readonly List<string> _bodies = [];

    private NativeAuthenticationStub(Handler handler)
    {
        handler.Stub = this;
        Client = new HttpClient(handler) { BaseAddress = Options.NativeAuthenticationAddress };
        Transport = new NativeAuthenticationTransport(Client);
    }

    /// <summary>The client the subject sends through.</summary>
    internal HttpClient Client { get; }

    /// <summary>The transport both native-authentication clients are built on.</summary>
    internal NativeAuthenticationTransport Transport { get; }

    /// <summary>Every path it was called on, in order.</summary>
    internal IReadOnlyList<string> Paths => _paths;

    /// <summary>Every form body it received, url-encoded as the client sent it.</summary>
    internal IReadOnlyList<string> Bodies => _bodies;

    /// <summary>The options a client built against this stub binds.</summary>
    internal static EntraOptions Options { get; } = new()
    {
        Instance = "https://finobostub.ciamlogin.com/",
        TenantId = "1f5b0e73-a2c4-4e08-9d6c-3a91c6f527b4",
        ClientId = ApiClientId,
        Domain = "finobostub.onmicrosoft.com",
        NativeClientId = NativeClientId,
    };

    /// <summary>The handle its <paramref name="poll"/>th completion poll answers, counted from one.</summary>
    internal static string ContinuationAfterPoll(int poll) => $"{ContinuationToken}-poll-{poll}";

    /// <summary>A tenant that completes every step and issues a session.</summary>
    internal static NativeAuthenticationStub Issuing(Guid accountId, string username) =>
        new(new Handler { Account = accountId, Username = username });

    /// <summary>A tenant that refuses at <paramref name="path"/> and answers the rest.</summary>
    internal static NativeAuthenticationStub Refusing(string path, HttpStatusCode status, string code) =>
        new(new Handler { RefusesAt = path, Status = status, Code = code });

    /// <summary>A tenant that refuses at the path and hands a fresh handle back with the refusal.</summary>
    internal static NativeAuthenticationStub RefusingWithAHandle(
        string path,
        HttpStatusCode status,
        string code) =>
        new(new Handler { RefusesAt = path, Status = status, Code = code, HandleOnRefusal = true });

    /// <summary>A tenant whose reset poll answers the statuses in order, repeating the last.</summary>
    internal static NativeAuthenticationStub Polling(params string[] statuses) =>
        new(new Handler { PollStatuses = statuses is [] ? ["succeeded"] : statuses });

    /// <summary>A tenant that issues a session, and asks for a credential before it will.</summary>
    internal static NativeAuthenticationStub DemandingACredential(Guid accountId, string username) =>
        new(new Handler { Account = accountId, Username = username, DemandsACredential = true });

    /// <summary>A tenant that cannot be reached at all.</summary>
    internal static NativeAuthenticationStub Unreachable() => new(new Handler { Unreachable = true });

    /// <summary>A tenant whose token step answers 200 with an empty body.</summary>
    internal static NativeAuthenticationStub WithoutASession() => new(new Handler { WithoutSession = true });

    /// <inheritdoc/>
    public void Dispose() => Client.Dispose();

    private sealed class Handler : HttpMessageHandler
    {
        internal NativeAuthenticationStub? Stub { get; set; }

        internal Guid Account { get; init; }

        internal string? Username { get; init; }

        internal string? RefusesAt { get; init; }

        internal HttpStatusCode Status { get; init; }

        internal string? Code { get; init; }

        internal bool Unreachable { get; init; }

        internal bool WithoutSession { get; init; }

        internal bool HandleOnRefusal { get; init; }

        internal bool DemandsACredential { get; init; }

        internal string[] PollStatuses { get; init; } = ["succeeded"];

        private int _codeSteps;

        private int _polls;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath.TrimStart('/').Split('/', 2)[^1] ?? string.Empty;

            Stub!._paths.Add(path);
            Stub._bodies.Add(request.Content is null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken));

            if (Unreachable)
            {
                throw new HttpRequestException("The stub refused the connection.");
            }

            if (string.Equals(RefusesAt, path, StringComparison.Ordinal))
            {
                return Answer(Status, Refusal());
            }

            // The tenant refuses to finish a registration on a code alone (D145).
            if (DemandsACredential && path.EndsWith("signup/v1.0/continue", StringComparison.Ordinal)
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

            if (path.EndsWith("poll_completion", StringComparison.Ordinal))
            {
                var poll = _polls++;

                // The last status repeats, so a never-finishing tenant is one entry; each poll
                // gets a fresh handle, so a client presenting the spent one is caught.
                return Answer(
                    HttpStatusCode.OK,
                    new JsonObject
                    {
                        ["status"] = PollStatuses[Math.Min(poll, PollStatuses.Length - 1)],
                        ["continuation_token"] = ContinuationAfterPoll(poll + 1),
                    });
            }

            return Answer(HttpStatusCode.OK, Granted(path));
        }

        private JsonObject Refusal()
        {
            var body = new JsonObject { ["error"] = Code };

            if (HandleOnRefusal)
            {
                body["continuation_token"] = ContinuationToken;
            }

            return body;
        }

        private JsonObject Granted(string path)
        {
            if (!path.EndsWith("token", StringComparison.Ordinal))
            {
                return new JsonObject { ["continuation_token"] = ContinuationToken };
            }

            return WithoutSession
                ? []
                : new JsonObject
                {
                    ["access_token"] = UnsignedToken.For(Account, Username),
                    ["refresh_token"] = "stubbed-refresh-token",
                    ["expires_in"] = 4272,
                };
        }

        private static HttpResponseMessage Answer(HttpStatusCode status, JsonObject body) =>
            new(status)
            {
                Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
            };
    }
}
