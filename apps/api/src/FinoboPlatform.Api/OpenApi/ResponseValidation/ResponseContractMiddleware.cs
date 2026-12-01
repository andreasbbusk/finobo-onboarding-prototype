using System.Text.Json;
using Json.Schema;
using Microsoft.Net.Http.Headers;

namespace FinoboPlatform.Api.OpenApi.ResponseValidation;

/// <summary>
/// Throws when an outgoing JSON body breaks its published response schema. See
/// <c>docs/api/reference/contract-enforcement.md</c>.
/// </summary>
internal sealed class ResponseContractMiddleware(RequestDelegate next, ResponseContractProvider contracts)
{
    /// <summary>Buffers the response, checks it against its schema, then writes it out.</summary>
    /// <exception cref="ResponseContractException">The body does not match its published schema.</exception>
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // Buffered, so a mismatch can still get the envelope: the handler can clear only a response
        // that has not started.
        var body = context.Response.Body;
        using var buffer = new MemoryStream();
        context.Response.Body = buffer;

        try
        {
            await next(context);

            // Nobody reads an aborted request's response, and its cancelled write may have left the body empty.
            if (context.RequestAborted.IsCancellationRequested)
            {
                return;
            }

            await VerifyAsync(context, buffer);
        }
        finally
        {
            context.Response.Body = body;
        }

        buffer.Position = 0;
        await buffer.CopyToAsync(body, context.RequestAborted);
    }

    private async Task VerifyAsync(HttpContext context, MemoryStream buffer)
    {
        // The endpoint is read after the handler ran, so this middleware does not depend
        // on where routing sits relative to it.
        if (context.GetEndpoint()?.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName is not { } operationId ||
            !IsJson(context.Response.ContentType))
        {
            return;
        }

        var contract = await contracts.GetAsync();
        if (!contract.TryGetSchema(operationId, context.Response.StatusCode, out var schema))
        {
            return;
        }

        var violations = await ViolationsAsync(schema, buffer, context.RequestAborted);
        if (violations.Count > 0)
        {
            throw new ResponseContractException(operationId, context.Response.StatusCode, violations);
        }
    }

    private static async Task<IReadOnlyList<string>> ViolationsAsync(
        JsonSchema schema,
        MemoryStream buffer,
        CancellationToken cancellationToken)
    {
        if (buffer.Length == 0)
        {
            return ["/: an empty body cannot satisfy the published schema"];
        }

        buffer.Position = 0;
        using var payload = await JsonDocument.ParseAsync(buffer, cancellationToken: cancellationToken);

        return ResponseContract.Violations(schema, payload.RootElement);
    }

    private static bool IsJson(string? contentType) =>
        MediaTypeHeaderValue.TryParse(contentType, out var parsed) &&
        parsed.MatchesMediaType("application/json");
}
