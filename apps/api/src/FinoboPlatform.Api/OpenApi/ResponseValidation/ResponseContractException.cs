namespace FinoboPlatform.Api.OpenApi.ResponseValidation;

/// <summary>
/// A response body that breaks its published schema. Not an <c>AppException</c>: it is our defect,
/// so the caller gets the opaque 500 and the detail goes to the log and Sentry.
/// </summary>
internal sealed class ResponseContractException(string operationId, int statusCode, IReadOnlyList<string> violations)
    : InvalidOperationException(Describe(operationId, statusCode, violations))
{
    private static string Describe(string operationId, int statusCode, IReadOnlyList<string> violations) =>
        $"Response {statusCode} of operation '{operationId}' does not match its OpenAPI schema: " +
        string.Join("; ", violations);
}
