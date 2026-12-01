using System.Text.Json.Nodes;

namespace FinoboPlatform.ContractTests.Support.Doubles;

/// <summary>An <c>emailOtpSend</c> callout body in the shape captured on dev (docs/api/reference/entra-otp-send-callout.md), with distinctive secrets.</summary>
internal static class OtpSendCalloutSamples
{
    /// <summary>The recipient, which no log line may contain.</summary>
    internal const string Address = "callout.recipient@example.com";

    /// <summary>The one-time code, which no log line may contain.</summary>
    internal const string Code = "48151623";

    /// <summary>The user's IP, which the router never reads.</summary>
    internal const string ClientIp = "203.0.113.77";

    /// <summary>The payload's correlation id.</summary>
    internal const string CorrelationId = "0b6f2e94-7c1d-4a58-b3e0-9d2c5f81a7e6";

    /// <summary>The listener that matched.</summary>
    internal const string ListenerId = "6d3a9f1e-0c74-4b2e-8a59-1f7e3c6d2b90";

    /// <summary>The extension that called.</summary>
    internal const string ExtensionId = "a92c5e07-3f81-4d6b-b4a0-8e1d7c2f9356";

    /// <summary>The application the user signs in to.</summary>
    internal const string ClientAppId = "07f4d424-3dd5-48ca-ba7b-61ef2764fa3a";

    /// <summary>Why the code is sent.</summary>
    internal const string RequestType = "signIn";

    /// <summary>The user's locale.</summary>
    internal const string Locale = "en-us";

    /// <summary>The user's market.</summary>
    internal const string Market = "en-us";

    /// <summary>The documented spelling of the code's key.</summary>
    internal const string DocumentedCodeKey = "oneTimeCode";

    /// <summary>The body for a callout from <paramref name="tenantId"/>.</summary>
    /// <param name="codeKey">The key the code is sent under; Microsoft's sample code reads <c>onetimecode</c>.</param>
    /// <param name="code"><see langword="null"/> leaves the code out.</param>
    /// <param name="correlationId"><see langword="null"/> leaves the correlation id out.</param>
    internal static string Body(
        Guid tenantId,
        string codeKey = DocumentedCodeKey,
        string? code = Code,
        string address = Address,
        string? correlationId = CorrelationId)
    {
        var otpContext = new JsonObject { ["identifier"] = address };
        if (code is not null)
        {
            otpContext[codeKey] = code;
        }

        return new JsonObject
        {
            ["type"] = "microsoft.graph.authenticationEvent.emailOtpSend",
            ["source"] = $"/tenants/{tenantId}/applications/{ClientAppId}",
            ["data"] = new JsonObject
            {
                ["@odata.type"] = "microsoft.graph.onOtpSendCalloutData",
                ["otpContext"] = otpContext,
                ["tenantId"] = tenantId.ToString(),
                ["authenticationEventListenerId"] = ListenerId,
                ["customAuthenticationExtensionId"] = ExtensionId,
                ["authenticationContext"] = AuthenticationContext(correlationId),
            },
        }.ToJsonString();
    }

    private static JsonObject AuthenticationContext(string? correlationId)
    {
        var context = new JsonObject
        {
            ["client"] = new JsonObject { ["ip"] = ClientIp, ["locale"] = Locale, ["market"] = Market },
            ["protocol"] = "UNDEFINED",
            ["requestType"] = RequestType,
            ["clientServicePrincipal"] = ServicePrincipal(),
            ["resourceServicePrincipal"] = ServicePrincipal(),
        };

        if (correlationId is not null)
        {
            context["correlationId"] = correlationId;
        }

        return context;
    }

    // Entra sends the same service principal as client and resource.
    private static JsonObject ServicePrincipal() => new()
    {
        ["id"] = "67bd5008-0b2f-4340-8d76-b5e96266b952",
        ["appId"] = ClientAppId,
        ["appDisplayName"] = "finobo-web-customers",
        ["displayName"] = "finobo-web-customers",
    };
}
