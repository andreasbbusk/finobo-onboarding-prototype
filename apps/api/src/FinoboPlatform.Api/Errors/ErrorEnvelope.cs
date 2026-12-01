using System.Text.Encodings.Web;
using System.Text.Json;
using FinoboPlatform.Core.Errors;

namespace FinoboPlatform.Api.Errors;

/// <summary>
/// The single writer of every error response; a second spelling of the envelope would break the
/// contract with nothing failing. See <c>docs/api/shared/errors.md</c>.
/// </summary>
internal static class ErrorEnvelope
{
    // Fixed here rather than taken from JsonOptions, so no service-wide setting can reshape the
    // envelope. The relaxed encoder keeps Danish text unescaped; its risk is HTML, not a JSON body.
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Writes the error envelope with the given status, code, message and details.</summary>
    internal static Task WriteAsync(
        HttpContext context,
        int status,
        ApiErrorCode code,
        string message,
        object? details = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.Response.StatusCode = status;
        var payload = new ErrorPayload(new ErrorBody(code.WireValue(), message, details));

        return context.Response.WriteAsJsonAsync(payload, SerializerOptions, cancellationToken);
    }
}
