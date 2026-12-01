using System.Text.Json;
using Xunit;

namespace FinoboPlatform.ContractTests.Support;

/// <summary>The error envelope as a test reads it: <c>{ "error": { code, message, details? } }</c>.</summary>
/// <param name="Details">Nullable, so an absent <c>details</c> is told apart from an empty one.</param>
internal sealed record ErrorEnvelopeView(string Code, string Message, JsonElement? Details)
{
    /// <summary>Reads the envelope out of a response body.</summary>
    internal static async Task<ErrorEnvelopeView> ReadAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        using var payload = JsonDocument.Parse(body);
        var error = payload.RootElement.GetProperty("error");

        return new ErrorEnvelopeView(
            error.GetProperty("code").GetString()!,
            error.GetProperty("message").GetString()!,
            error.TryGetProperty("details", out var details) ? details.Clone() : null);
    }
}
