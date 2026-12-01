using FinoboPlatform.Core.Errors;

namespace FinoboPlatform.Api.OpenApi.RequestValidation;

/// <summary>
/// Turns a failed request validation into <see cref="BadRequestException"/>, so it reaches
/// the client through the one error path instead of RFC 9457 <c>ProblemDetails</c>.
/// </summary>
internal sealed class RequestValidationProblemTranslator : IProblemDetailsService
{
    /// <summary>
    /// Claims a validation problem and declines everything else, so this service cannot
    /// quietly become a second answer for a path it was not written for.
    /// </summary>
    /// <returns>Always <c>false</c> — the one case it claims leaves by throwing.</returns>
    // Throws rather than writes, so the rejection gets PlatformExceptionHandler's 4xx log line and
    // stays out of Sentry. Nothing is written yet, so the handler can still clear the response.
    public ValueTask<bool> TryWriteAsync(ProblemDetailsContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.ProblemDetails is HttpValidationProblemDetails validation)
        {
            throw BadRequestException.FromRequestValidation(validation.Errors);
        }

        return ValueTask.FromResult(false);
    }

    /// <summary>Mirrors the framework's own <c>ProblemDetailsService</c>.</summary>
    /// <exception cref="InvalidOperationException">
    /// The context is not a validation problem, which is a wiring mistake.
    /// </exception>
    public async ValueTask WriteAsync(ProblemDetailsContext context)
    {
        if (!await TryWriteAsync(context))
        {
            throw new InvalidOperationException(
                $"{nameof(RequestValidationProblemTranslator)} answers request-validation problems only.");
        }
    }
}
