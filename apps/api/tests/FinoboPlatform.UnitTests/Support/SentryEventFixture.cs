using System.Buffers;
using System.Text;
using System.Text.Json;
using Sentry.Protocol;

namespace FinoboPlatform.UnitTests.Support;

/// <summary>An error event with PII in every section it can reach, from headers to a stack frame's variables.</summary>
internal static class SentryEventFixture
{
    /// <summary>The fixture's email, which an error event's own fields keep and its breadcrumbs lose.</summary>
    internal const string Email = "user@example.com";

    /// <summary>Values that must never appear in a payload leaving the process, error event or not.</summary>
    internal static IReadOnlyList<string> SecretValues { get; } =
    [
        "hunter2",
        "654321",
        "Bearer eyJ",
        "finobo_at=x",
        "query-token-1",
    ];

    /// <summary>Builds the event, with a <see cref="SecretValues"/> entry in every section.</summary>
    internal static SentryEvent Build()
    {
        var sentryEvent = new SentryEvent
        {
            Level = SentryLevel.Error,
            TransactionName = "POST /api/auth/login",
            Request = BuildRequest(),
            User = new SentryUser { Email = Email, Id = "user-1" },
            SentryExceptions = [BuildException()],
        };

        sentryEvent.Contexts.OperatingSystem.Name = "Linux";
        sentryEvent.Contexts.Runtime.Name = "node";
        sentryEvent.SetExtra("phone", "+4512345678");
        sentryEvent.SetExtra("offerId", "offer-9");
        sentryEvent.AddBreadcrumb(BuildBreadcrumb());

        return sentryEvent;
    }

    /// <summary>The payload as the SDK's own writer puts it on the wire.</summary>
    internal static string Serialize(ISentryJsonSerializable payload)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            payload.WriteTo(writer, logger: null);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>The same serialization, parsed back so a test can walk it.</summary>
    internal static System.Text.Json.Nodes.JsonNode SerializeToNode(ISentryJsonSerializable payload) =>
        System.Text.Json.Nodes.JsonNode.Parse(Serialize(payload))!;

    /// <summary>A dictionary nested <paramref name="depth"/> levels deep, for the recursion cap.</summary>
    internal static Dictionary<string, object> NestedToDepth(int depth)
    {
        var deepest = new Dictionary<string, object> { ["offerId"] = "offer-9" };
        for (var level = 0; level < depth; level++)
        {
            deepest = new Dictionary<string, object> { ["nested"] = deepest };
        }

        return deepest;
    }

    private static SentryRequest BuildRequest()
    {
        var request = new SentryRequest
        {
            Method = "POST",
            Url = "https://api.example.com/api/auth/login",
            QueryString = $"email={Email}&token=query-token-1&next=/dashboard",
            Data = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["email"] = Email,
                ["password"] = "hunter2",
                ["loans"] = new[]
                {
                    new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        ["remainingDebt"] = 1_000_000,
                        ["offerId"] = "offer-9",
                    },
                },
            },
        };

        request.Headers["authorization"] = "Bearer eyJ...";
        request.Headers["user-agent"] = "xunit";
        request.Headers["cookie"] = "finobo_at=x";
        return request;
    }

    private static SentryException BuildException()
    {
        var frame = new SentryStackFrame
        {
            FileName = "auth.service.ts",
            Function = "login",
            LineNumber = 71,
        };

        frame.Vars["email"] = Email;
        frame.Vars["password"] = "hunter2";
        frame.Vars["code"] = "654321";
        frame.Vars["offerId"] = "offer-9";

        return new SentryException
        {
            Type = "Error",
            Value = $"signInWithPassword failed for {Email}",
            Stacktrace = new SentryStackTrace { Frames = [frame] },
        };
    }

    private static Breadcrumb BuildBreadcrumb() =>
        new(
            message: $"The tenant rejected {Email}",
            type: "http",
            data: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["token"] = "eyJ...",
                ["status_code"] = "400",
            },
            category: "http",
            level: BreadcrumbLevel.Info);
}
