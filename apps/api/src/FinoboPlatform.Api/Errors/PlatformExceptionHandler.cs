using System.Text.Json;
using System.Text.RegularExpressions;
using FinoboPlatform.Core.Errors;
using Microsoft.AspNetCore.Diagnostics;

namespace FinoboPlatform.Api.Errors;

/// <summary>
/// Maps a thrown exception onto the error envelope and writes the log line that carries its
/// visibility. See <c>docs/api/shared/errors.md</c>.
/// </summary>
internal sealed partial class PlatformExceptionHandler(ILogger<PlatformExceptionHandler> logger)
{
    /// <summary>Reported for a required body property the request left out.</summary>
    internal const string MissingPropertyMessage = "Required";

    /// <summary>Reported for a body value or key that could not be read.</summary>
    internal const string UnreadableValueMessage = "Invalid";

    /// <summary>Classifies the unhandled exception, records it, and writes the envelope.</summary>
    internal Task HandleAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
        var mappedError = Classify(exception);

        Record(context, exception, mappedError);

        return ErrorEnvelope.WriteAsync(
            context,
            mappedError.Status,
            mappedError.Code,
            mappedError.Message,
            mappedError.Details,
            context.RequestAborted);
    }

    private static MappedError Classify(Exception? exception) => exception switch
    {
        AppException appError => new MappedError(appError.Status, appError.Code, appError.Message, appError.Details),

        // Before the general 4xx branch, which would claim it, and with our own message: the
        // framework's text names a C# parameter and type.
        BadHttpRequestException { InnerException: JsonException readError, StatusCode: >= 400 and < 500 } requestError =>
            new MappedError(
                requestError.StatusCode,
                ApiErrorCode.BadRequest,
                BadRequestException.RequestValidationFailed,
                UnreadableBodyDetails(readError)),

        BadHttpRequestException requestError when requestError.StatusCode is >= 400 and < 500 =>
            new MappedError(requestError.StatusCode, ApiErrorCode.BadRequest, requestError.Message, Details: null),

        _ => new MappedError(
            500,
            ApiErrorCode.InternalError,
            InternalErrorException.DefaultMessage,
            Details: null),
    };

    // Keyed by the JSON path, never by the serializer's message, which names CLR types.
    private static Dictionary<string, string[]> UnreadableBodyDetails(JsonException readError)
    {
        var location = PlainPath().Match(readError.Path ?? "$").Value;
        var missingNamesMatch = MissingProperties().Match(readError.Message);

        return missingNamesMatch.Success
            ? missingNamesMatch.Groups["name"].Captures.ToDictionary(
                nameCapture => $"{location}.{nameCapture.Value}",
                _ => new[] { MissingPropertyMessage })
            : new() { [location] = [UnreadableValueMessage] };
    }

    // A caller's key reaches the path verbatim, so the path stops before any segment that is not a
    // whole plain name or index.
    [GeneratedRegex(@"^\$(\.[A-Za-z_][A-Za-z0-9_]*(?=[.\[]|$)|\[[0-9]+\])*")]
    private static partial Regex PlainPath();

    // System.Text.Json lists the absent JSON names, quoted, after the CLR type's name.
    [GeneratedRegex(@"missing required properties including: (?:'(?<name>[A-Za-z_][A-Za-z0-9_]*)'\W*)+$")]
    private static partial Regex MissingProperties();

    /// <summary>The 4xx-versus-5xx split as it reaches the operator.</summary>
    private void Record(HttpContext context, Exception? exception, MappedError mappedError)
    {
        if (mappedError.Status >= 500)
        {
            LogUnhandledError(context.TraceIdentifier, mappedError.Status, mappedError.Code.WireValue(), exception);
            return;
        }

        LogExpectedClientError(
            context.TraceIdentifier,
            mappedError.Status,
            mappedError.Code.WireValue(),
            context.Request.Method,
            context.Request.Path.Value ?? string.Empty,
            mappedError.Message);
    }

    /// <summary>What the envelope will say, before it says it.</summary>
    private readonly record struct MappedError(int Status, ApiErrorCode Code, string Message, object? Details);

    // Sentry keeps only 5xx, so this line is all the 4xx visibility. It omits `details` (it can
    // carry a challenge token) and the query string, which the arrival line does log.
    [LoggerMessage(
        EventId = 3,
        Level = LogLevel.Warning,
        Message = "expected client error {RequestId} {StatusCode} {ErrorCode} {Method} {Path} {ErrorMessage}")]
    private partial void LogExpectedClientError(
        string requestId,
        int statusCode,
        string errorCode,
        string method,
        string path,
        string errorMessage);

    [LoggerMessage(
        EventId = 4,
        Level = LogLevel.Error,
        Message = "unhandled error {RequestId} {StatusCode} {ErrorCode}")]
    private partial void LogUnhandledError(
        string requestId,
        int statusCode,
        string errorCode,
        Exception? exception);
}
