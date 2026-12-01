namespace FinoboPlatform.EntraMailRouter;

/// <summary>The liveness answer. Needs no credential.</summary>
/// <param name="Status">Always <c>ok</c>.</param>
internal sealed record HealthResponse(string Status);
